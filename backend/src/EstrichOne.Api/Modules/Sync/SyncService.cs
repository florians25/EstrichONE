using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Sync;

public sealed record PushResponse(IReadOnlyList<SyncOperationResult> Results);

public sealed record SyncChange(string EntityType, Guid Id, bool Deleted, JsonNode? Data);

/// <param name="VisibleBauakteIds">Mit includeScope: Bauakten, die offline auf dem Gerät liegen (zugeteilte; mit „alle offline“ alle).</param>
/// <param name="AssignedBauakteIds">Mit includeScope: davon die, die der Benutzer bearbeiten darf (zugeteilt bzw. „Alle Bauakten bearbeiten“).
/// Die übrigen zeigen die Apps schreibgeschützt.</param>
public sealed record PullResponse(IReadOnlyList<SyncChange> Changes, string Cursor, bool HasMore, IReadOnlyList<Guid>? VisibleBauakteIds,
    IReadOnlyList<Guid>? AssignedBauakteIds = null);

/// <summary>
/// Verarbeitet Outbox-Operationen und liefert Änderungen (docs/sync-protokoll.md, docs/reengineering/15).
/// </summary>
internal sealed partial class SyncService(
    IServiceScopeFactory scopes,
    EstrichOneDbContext db,
    IEnumerable<ISyncOperationHandler> handlers,
    IEnumerable<ISyncEntitySource> sources,
    ICurrentUser currentUser,
    ISessionDevices sessionDevices,
    IBauakteAccess bauakten,
    IUserPermissions permissions,
    TimeProvider clock,
    ILogger<SyncService> logger)
{
    public const int MaxOperationsPerPush = 100;
    public const int MaxChangesPerPull = 500;
    public const int MaxBauaktenPerSnapshot = 50;

    private readonly Dictionary<string, ISyncOperationHandler> _handlers = handlers
        .SelectMany(handler => handler.OperationTypes.Select(type => (type, handler)))
        .ToDictionary(pair => pair.type, pair => pair.handler, StringComparer.Ordinal);

    private readonly Dictionary<string, ISyncEntitySource> _sources = sources.ToDictionary(source => source.EntityType, StringComparer.Ordinal);

    public async Task<PushResponse> PushAsync(IReadOnlyList<SyncOperation> operations, CancellationToken cancellationToken)
    {
        var deviceId = await sessionDevices.GetCurrentSessionDeviceAsync(cancellationToken);
        var results = new List<SyncOperationResult>(operations.Count);
        foreach (var operation in operations)
        {
            results.Add(await ApplyOneAsync(operation, deviceId, cancellationToken));
        }

        return new PushResponse(results);
    }

    private async Task<SyncOperationResult> ApplyOneAsync(SyncOperation operation, Guid? deviceId, CancellationToken cancellationToken)
    {
        var earlier = await db.Set<ProcessedOperation>().AsNoTracking().SingleOrDefaultAsync(op => op.OpId == operation.OpId, cancellationToken);
        if (earlier is not null)
        {
            return earlier.UserId == currentUser.UserId
                ? Restore(earlier) with { Status = SyncOperationStatus.Duplicate }
                : SyncOperationResult.Rejected(operation.OpId, "OP_ID_CONFLICT", "Diese Operations-ID wurde bereits von einem anderen Benutzer verwendet.");
        }

        if (!_handlers.TryGetValue(operation.Type, out var handler))
        {
            return SyncOperationResult.Rejected(operation.OpId, "UNKNOWN_OPERATION", $"Unbekannte Operation „{operation.Type}“.");
        }

        // Jede Operation in eigenem Scope und eigener Transaktion: Eine abgelehnte Operation blockiert die übrigen nicht.
        await using var scope = scopes.CreateAsyncScope();
        var scopedDb = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var scopedHandler = scope.ServiceProvider.GetServices<ISyncOperationHandler>().First(h => h.GetType() == handler.GetType());
        await using var transaction = await scopedDb.Database.BeginTransactionAsync(cancellationToken);
        SyncOperationResult result;
        try
        {
            result = await scopedHandler.ApplyAsync(operation, cancellationToken);
        }
        catch (SyncValidationException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return await StoreRejectionAsync(operation, deviceId, SyncOperationResult.Rejected(operation.OpId, "VALIDATION_FAILED", exception.Message), cancellationToken);
        }
        catch (Organization.Exports.NumberRangeExhaustedException exception)
        {
            // Nummernkreis ausgeschöpft (z. B. Kunde aus der App): nur diese Operation ablehnen, mit Hinweis für das Büro.
            await transaction.RollbackAsync(cancellationToken);
            return await StoreRejectionAsync(operation, deviceId, SyncOperationResult.Rejected(operation.OpId, exception.ErrorCode, exception.Message), cancellationToken);
        }
        catch (JsonException exception)
        {
            // Rückfallebene für Nutzdaten, die ein Handler direkt (ohne SyncPayload.Value) liest: Ein nicht lesbarer
            // Feldwert lehnt nur diese Operation ab, statt die ganze Anfrage mit 500 scheitern zu lassen.
            await transaction.RollbackAsync(cancellationToken);
            var field = exception.Path is { Length: > 2 } path ? path.TrimStart('$', '.') : "Nutzdaten";
            return await StoreRejectionAsync(operation, deviceId,
                SyncOperationResult.Rejected(operation.OpId, "VALIDATION_FAILED", $"Ungültiger Wert für „{field}“."), cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Parallel geändert – nicht speichern, der Client sendet die Operation erneut.
            await transaction.RollbackAsync(cancellationToken);
            return SyncOperationResult.Rejected(operation.OpId, "RETRY_LATER", "Der Datensatz wurde gerade parallel geändert. Bitte erneut senden.");
        }

        if (result.Status == SyncOperationStatus.Rejected)
        {
            await transaction.RollbackAsync(cancellationToken);
            return await StoreRejectionAsync(operation, deviceId, result, cancellationToken);
        }

        scopedDb.ChangeTracker.Clear();
        scopedDb.Add(new ProcessedOperation(operation, currentUser.UserId, deviceId, result.Status, Serialize(result), clock.GetUtcNow()));
        try
        {
            await scopedDb.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (!await IsProcessedAsync(operation.OpId, cancellationToken))
            {
                throw;
            }

            // Dieselbe Operation kam parallel doppelt an; die andere Anfrage hat gewonnen.
            return await ApplyOneAsync(operation, deviceId, cancellationToken);
        }

        return result;
    }

    private async Task<SyncOperationResult> StoreRejectionAsync(SyncOperation operation, Guid? deviceId, SyncOperationResult result, CancellationToken cancellationToken)
    {
        // Abgelehnte Operationen bleiben (mit Nutzdaten) nachvollziehbar, z. B. Fotos zu einer gelöschten Bauakte.
        var stored = result with { Entity = new JsonObject { ["payload"] = operation.Payload.DeepClone() } };
        await using var scope = scopes.CreateAsyncScope();
        var scopedDb = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        scopedDb.Add(new ProcessedOperation(operation, currentUser.UserId, deviceId, SyncOperationStatus.Rejected, Serialize(stored), clock.GetUtcNow()));
        try
        {
            await scopedDb.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            LogRejectionNotStored(logger, operation.OpId, exception.GetType().Name);
        }

        return result;
    }

    private async Task<bool> IsProcessedAsync(Guid opId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<ProcessedOperation>().AnyAsync(op => op.OpId == opId, cancellationToken);
    }

    public async Task<(PullResponse? Response, bool ResyncRequired)> PullAsync(string? cursor, int limit, bool includeScope, CancellationToken cancellationToken)
    {
        var epoch = await db.Database.SqlQuery<Guid>($"SELECT instance_epoch AS \"Value\" FROM system_state").SingleAsync(cancellationToken);
        var (txid, seq) = (0UL, 0L);
        if (cursor is not null)
        {
            if (!TryDecode(cursor, out var cursorEpoch, out txid, out seq) || cursorEpoch != epoch)
            {
                return (null, true);
            }
        }

        var take = Math.Clamp(limit, 1, MaxChangesPerPull);
        var rows = await db.Database.SqlQuery<ChangeRow>($"""
            SELECT entity_type, entity_id, bauakte_id, deleted, txid::text::numeric(20,0) AS txid, seq
            FROM change_log
            WHERE (txid, seq) > ({txid.ToString(CultureInfo.InvariantCulture)}::xid8, {seq})
              AND txid < pg_snapshot_xmin(pg_current_snapshot())
            ORDER BY txid, seq
            LIMIT {take + 1}
            """).ToListAsync(cancellationToken);

        var hasMore = rows.Count > take;
        rows = rows.Take(take).ToList();

        // Offline nur der Abgleichsumfang (zugeteilte Bauakten); alle übrigen sehen die Apps online (Liste, Suche, Kopf).
        var visible = (await (await bauakten.SyncScopeAsync(db.Set<Bauakte>().IgnoreQueryFilters([QueryFilters.NotDeleted]), cancellationToken))
            .Select(b => b.Id).ToListAsync(cancellationToken)).ToHashSet();
        var granted = await permissions.GetAsync(cancellationToken);

        // Inhalte einer Bauakte zusätzlich nur mit dem Leserecht ihrer Quelle (z. B. Aufgaben nur mit „Aufgaben sehen“).
        var visibleRows = rows.Where(row => _sources.TryGetValue(row.EntityType, out var source)
            && (row.BauakteId is not { } bauakteId || visible.Contains(bauakteId))
            && (source.RequiredPermission is null || granted.Contains(source.RequiredPermission))).ToList();

        var changes = new List<SyncChange>(visibleRows.Count);
        foreach (var group in visibleRows.GroupBy(row => row.EntityType))
        {
            var live = group.Where(row => !row.Deleted).Select(row => row.EntityId).ToList();
            var data = live.Count > 0 ? await _sources[group.Key].LoadAsync(live, cancellationToken) : new Dictionary<Guid, JsonNode>();
            changes.AddRange(group.Select(row => new SyncChange(row.EntityType, row.EntityId, row.Deleted || !data.ContainsKey(row.EntityId),
                data.GetValueOrDefault(row.EntityId))));
        }

        var last = rows.LastOrDefault();
        var nextCursor = last is null ? cursor ?? Encode(epoch, 0, 0) : Encode(epoch, (ulong)last.Txid, last.Seq);
        var ordered = changes.OrderBy(change => rows.FindIndex(row => row.EntityId == change.Id && row.EntityType == change.EntityType)).ToList();
        List<Guid>? writable = null;
        if (includeScope)
        {
            writable = (await (await bauakten.WritableAsync(db.Set<Bauakte>(), cancellationToken)).Select(b => b.Id).ToListAsync(cancellationToken))
                .Where(visible.Contains).Order().ToList();
        }

        return (new PullResponse(ordered, nextCursor, hasMore, includeScope ? visible.Order().ToList() : null, writable), false);
    }

    /// <summary>
    /// Vollständiger aktueller Stand sichtbarer Bauakten mit allem, was an ihnen hängt. Der Änderungsfeed liefert
    /// nur Änderungen – wird eine Bauakte erst später sichtbar (z. B. eingeplant oder zugewiesen), fehlt dem Gerät
    /// sonst ihr bisheriger Inhalt. Nicht (mehr) sichtbare oder gelöschte Bauakten stehen in <c>Missing</c>.
    /// </summary>
    public async Task<SnapshotResponse> SnapshotAsync(IReadOnlyList<Guid> bauakteIds, CancellationToken cancellationToken)
    {
        var visible = await (await bauakten.SyncScopeAsync(db.Set<Bauakte>(), cancellationToken))
            .Where(b => bauakteIds.Contains(b.Id)).Select(b => b.Id).ToListAsync(cancellationToken);
        var missing = bauakteIds.Except(visible).ToList();
        if (visible.Count == 0)
        {
            return new SnapshotResponse([], missing);
        }

        var ids = visible.ToArray();
        var rows = await db.Database.SqlQuery<SnapshotRow>($"""
            SELECT DISTINCT entity_type, entity_id FROM change_log WHERE bauakte_id = ANY({ids})
            """).ToListAsync(cancellationToken);

        var granted = await permissions.GetAsync(cancellationToken);
        var changes = new List<SyncChange>();
        foreach (var group in rows.GroupBy(row => row.EntityType))
        {
            if (!_sources.TryGetValue(group.Key, out var source)
                || (source.RequiredPermission is { } required && !granted.Contains(required)))
            {
                continue;
            }

            var entityIds = group.Select(row => row.EntityId).Distinct().ToList();
            var data = await source.LoadAsync(entityIds, cancellationToken);
            changes.AddRange(entityIds.Select(id => new SyncChange(group.Key, id, !data.ContainsKey(id), data.GetValueOrDefault(id))));
        }

        // Bauakten zuerst, damit Inhalte ihre Bauakte vorfinden.
        return new SnapshotResponse(changes.OrderBy(change => change.EntityType == "bauakte" ? 0 : 1).ToList(), missing);
    }

    private sealed record SnapshotRow(string EntityType, Guid EntityId);

    private static SyncOperationResult Restore(ProcessedOperation earlier) =>
        JsonSerializer.Deserialize<SyncOperationResult>(earlier.Result, SyncPayload.Json)!;

    private static string Serialize(SyncOperationResult result) => JsonSerializer.Serialize(result, SyncPayload.Json);

    private static string Encode(Guid epoch, ulong txid, long seq) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{epoch:N}:{txid}:{seq}")));

    private static bool TryDecode(string cursor, out Guid epoch, out ulong txid, out long seq)
    {
        epoch = default;
        txid = 0;
        seq = 0;
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':');
            return parts.Length == 3 && Guid.TryParseExact(parts[0], "N", out epoch)
                && ulong.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out txid)
                && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out seq);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private sealed record ChangeRow(string EntityType, Guid EntityId, Guid? BauakteId, bool Deleted, decimal Txid, long Seq);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Abgelehnte Sync-Operation {OpId} konnte nicht protokolliert werden ({Reason})")]
    private static partial void LogRejectionNotStored(ILogger logger, Guid opId, string reason);
}
