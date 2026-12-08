using System.Threading.Channels;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>
/// Hintergrundauftrag „Kunden aus Lexware übernehmen“: arbeitet die ausgewählten Kontakte nacheinander ab (je Kontakt eigene
/// Speicherung, damit ein Fehler nicht den ganzen Auftrag zurückrollt) und meldet den Fortschritt. Die Kontakte kommen aus der
/// zwischengespeicherten Kontaktliste (seitenweise geladen); fehlt einer, wird er einzeln abgerufen (Ratenbegrenzung im
/// <see cref="LexwareClient"/>). Es läuft höchstens ein Auftrag zugleich.
/// </summary>
internal sealed partial class LexwareImportJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LexwareImportJob> logger) : BackgroundService
{
    private const int MaxIssues = 200;
    private readonly Channel<(IReadOnlyList<LexwareImportItem> Items, Guid UserId)> _queue =
        Channel.CreateBounded<(IReadOnlyList<LexwareImportItem>, Guid)>(1);
    private readonly Lock _lock = new();
    private LexwareImportJobStatus _status = new(false, 0, 0, 0, 0, 0, 0, null, null, null, []);

    public LexwareImportJobStatus Status
    {
        get
        {
            lock (_lock)
            {
                return _status;
            }
        }
    }

    /// <summary>Startet den Auftrag; <c>false</c>, wenn bereits einer läuft.</summary>
    public bool TryStart(IReadOnlyList<LexwareImportItem> items, Guid userId)
    {
        lock (_lock)
        {
            if (_status.Running)
            {
                return false;
            }

            _status = new LexwareImportJobStatus(true, items.Count, 0, 0, 0, 0, 0, clock.GetUtcNow(), null, "Wird gestartet", []);
        }

        if (!_queue.Writer.TryWrite((items, userId)))
        {
            Update(s => s with { Running = false, FinishedAt = clock.GetUtcNow(), Message = "Nicht gestartet: Es läuft bereits eine Übernahme." });
            return false;
        }

        return true;
    }

    private void Update(Func<LexwareImportJobStatus, LexwareImportJobStatus> change)
    {
        lock (_lock)
        {
            _status = change(_status);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var (items, userId) in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await RunAsync(items, userId, stoppingToken);
                    Update(s => s with { Running = false, FinishedAt = clock.GetUtcNow(), Message = "Fertig" });
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(logger, exception);
                    Update(s => s with
                    {
                        Running = false, FinishedAt = clock.GetUtcNow(),
                        Message = exception is LexwareException lexware ? "Abgebrochen: " + lexware.Message : "Abgebrochen: Unerwarteter Fehler. Bitte erneut versuchen.",
                    });
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Server wird beendet.
        }
    }

    internal async Task RunAsync(IReadOnlyList<LexwareImportItem> items, Guid userId, CancellationToken cancellationToken)
    {
        IReadOnlyList<LexwareContact> remote;
        List<Contact> customers;
        Dictionary<Guid, string> links;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var lexware = scope.ServiceProvider.GetRequiredService<LexwareService>();
            Update(s => s with { Message = "Kontakte werden aus Lexware Office geladen" });
            (remote, _) = await lexware.ContactsAsync(await lexware.SettingsAsync(cancellationToken), refresh: false, cancellationToken);
            (customers, links) = await LexwareCustomerImport.CustomersAsync(lexware.Db, cancellationToken);
        }

        var byId = remote.ToDictionary(c => c.Id, StringComparer.Ordinal);
        Update(s => s with { Message = "Kunden werden übernommen" });
        foreach (var item in items.DistinctBy(i => i.LexwareContactId, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var scope = scopes.CreateAsyncScope();
            var lexware = scope.ServiceProvider.GetRequiredService<LexwareService>();
            var import = scope.ServiceProvider.GetRequiredService<LexwareCustomerImport>();
            var changes = scope.ServiceProvider.GetRequiredService<LexwareChangeSyncService>();
            string name = item.LexwareContactId;
            try
            {
                var contact = byId.GetValueOrDefault(item.LexwareContactId)
                    ?? await lexware.Client.GetContactAsync(lexware.Connection(await lexware.SettingsAsync(cancellationToken)), item.LexwareContactId, cancellationToken);
                name = contact.Name;
                var (outcome, reason) = await import.ImportOneAsync(contact, item, userId, customers, links, changes, cancellationToken);
                Update(s => outcome switch
                {
                    LexwareImportOutcome.Created => s with { Processed = s.Processed + 1, Created = s.Created + 1 },
                    LexwareImportOutcome.Linked => s with { Processed = s.Processed + 1, Linked = s.Linked + 1 },
                    _ => Issue(s with { Processed = s.Processed + 1, Skipped = s.Skipped + 1 }, item.LexwareContactId, contact.Name, reason ?? "übersprungen"),
                });
            }
            catch (Exception exception) when (exception is LexwareException or DbUpdateException or NumberRangeExhaustedException)
            {
                var reason = exception switch
                {
                    LexwareException lexwareError => lexwareError.Message,
                    NumberRangeExhaustedException exhausted => exhausted.Message,
                    DbUpdateException update when LexwareService.UniqueViolation(update) is { } unique => unique.Message,
                    _ => "Speichern nicht möglich",
                };
                var failed = exception is not LexwareException { Code: "ALREADY_LINKED" };
                Update(s => Issue(failed ? s with { Processed = s.Processed + 1, Failed = s.Failed + 1 } : s with { Processed = s.Processed + 1, Skipped = s.Skipped + 1 },
                    item.LexwareContactId, name, reason));
                if (exception is NumberRangeExhaustedException)
                {
                    throw new LexwareException("NUMBERS_EXHAUSTED", exception.Message);
                }
            }
        }

        await using var summaryScope = scopes.CreateAsyncScope();
        var db = summaryScope.ServiceProvider.GetRequiredService<Infrastructure.Persistence.EstrichOneDbContext>();
        var status = Status;
        summaryScope.ServiceProvider.GetRequiredService<IAuditLog>().Record("lexware.contacts_bulk_imported", userId, null, null,
            new Dictionary<string, string?>
            {
                ["selected"] = Text(status.Total), ["created"] = Text(status.Created), ["linked"] = Text(status.Linked),
                ["skipped"] = Text(status.Skipped), ["failed"] = Text(status.Failed),
            });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Text(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static LexwareImportJobStatus Issue(LexwareImportJobStatus status, string id, string name, string reason) =>
        status.Issues.Count >= MaxIssues ? status : status with { Issues = [.. status.Issues, new LexwareImportIssue(id, name, reason)] };

    [LoggerMessage(Level = LogLevel.Error, Message = "Übernahme der Kunden aus Lexware Office abgebrochen")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
