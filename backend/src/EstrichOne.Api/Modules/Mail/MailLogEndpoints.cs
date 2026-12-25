using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Mail;

/// <param name="Source">Art der Mail: <c>Category</c>, bei internen Mails die Vorlage.</param>
/// <param name="SenderName">Benutzer, der die Mail ausgelöst hat; leer bei automatischen Mails.</param>
/// <param name="HasContent">Inhalt noch gespeichert (nur bis zum Versand); Voraussetzung für erneutes Senden.</param>
public sealed record MailLogRow(
    Guid Id, DateTimeOffset CreatedAt, string To, string? Cc, string? Bcc, string Subject, string? Source, string? FromName, string? FromAddress, string? ReplyTo,
    MailStatus Status, int Attempts, DateTimeOffset? NextAttemptAt, DateTimeOffset? SentAt, string? Error, string? AttachmentNames, bool Automatic,
    string? SenderName, Guid? BauakteId, Guid? ContactId, bool HasContent);

public sealed record MailLogCounts(int Queued, int Sent, int Failed, int Skipped);

/// <param name="Counts">Anzahl je Status im gewählten Zeitraum und mit dem Suchtext, unabhängig vom Statusfilter.</param>
public sealed record MailLogPage(IReadOnlyList<MailLogRow> Items, int Total, MailLogCounts Counts);

public enum MailLogAction
{
    /// <summary>Fehlgeschlagene erneut senden, wartende sofort.</summary>
    Retry,

    /// <summary>Wartende E-Mails nicht mehr senden.</summary>
    Cancel,

    /// <summary>Einträge aus dem Protokoll entfernen; wartende sind ausgenommen.</summary>
    Delete,
}

public sealed record MailLogActionRequest(MailLogAction Action, [property: Required, MinLength(1), MaxLength(500)] IReadOnlyList<Guid> Ids);

/// <param name="Ignored">Einträge, für die die Aktion nicht möglich war (anderer Status, Inhalt nicht mehr vorhanden).</param>
public sealed record MailLogActionResult(int Done, int Ignored);

public sealed record MailLogCleanupRequest([property: Range(30, 3650)] int OlderThanDays);

/// <summary>Versandprotokoll für Administratoren: suchen, Einzelheiten, erneut senden, abbrechen, löschen, aufräumen.</summary>
internal static class MailLogEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var log = api.MapGroup("/mail/log").WithTags("E-Mail").RequirePermission(Permissions.SettingsManage);
        log.MapGet("/search", SearchAsync).WithName("SearchMailLog").WithSummary("Versandprotokoll mit Filtern, seitenweise");
        log.MapPost("/actions", ActAsync).WithName("ManageMailLog").WithSummary("Ausgewählte E-Mails erneut senden, abbrechen oder aus dem Protokoll löschen");
        log.MapPost("/cleanup", CleanupAsync).WithName("CleanupMailLog").WithSummary("Abgeschlossene Einträge löschen, die älter als die angegebenen Tage sind");
    }

    private static async Task<Ok<MailLogPage>> SearchAsync(EstrichOneDbContext db, CancellationToken cancellationToken, string? search = null, string? status = null,
        string? kind = null, DateTimeOffset? from = null, DateTimeOffset? to = null, int skip = 0, int take = 50)
    {
        var query = db.Set<MailLogEntry>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            query = query.Where(m => EF.Functions.ILike(m.To, pattern, "\\") || EF.Functions.ILike(m.Subject, pattern, "\\") || (m.Cc != null && EF.Functions.ILike(m.Cc, pattern, "\\"))
                || (m.Bcc != null && EF.Functions.ILike(m.Bcc, pattern, "\\")) || (m.AttachmentNames != null && EF.Functions.ILike(m.AttachmentNames, pattern, "\\")));
        }

        query = kind switch
        {
            "customer" => query.Where(m => m.Category != null && m.Category.StartsWith("customer.")),
            "internal" => query.Where(m => m.Category == null || !m.Category.StartsWith("customer.")),
            _ => query,
        };
        if (from is { } start)
        {
            var at = start.ToUniversalTime();
            query = query.Where(m => m.CreatedAt >= at);
        }

        if (to is { } end)
        {
            var at = end.ToUniversalTime();
            query = query.Where(m => m.CreatedAt < at);
        }

        var counts = (await query.GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken)).ToDictionary(g => g.Key, g => g.Count);
        // Werte wie in der Antwort (queued, sent, failed, skipped), daher ohne Beachtung der Großschreibung.
        MailStatus? only = Enum.TryParse<MailStatus>(status, ignoreCase: true, out var parsed) ? parsed : null;
        if (only is { } wanted)
        {
            query = query.Where(m => m.Status == wanted);
        }

        var items = await query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Skip(Math.Max(skip, 0)).Take(Math.Clamp(take, 1, 200))
            .Select(m => new MailLogRow(m.Id, m.CreatedAt, m.To, m.Cc, m.Bcc, m.Subject, m.TemplateKey ?? m.Category, m.FromName, m.FromAddress, m.ReplyTo, m.Status, m.Attempts,
                m.Status == MailStatus.Queued ? m.NextAttemptAt : null, m.SentAt, m.Error, m.AttachmentNames, m.AutomaticType != null,
                db.Set<User>().Where(u => u.Id == m.SenderUserId).Select(u => u.DisplayName).FirstOrDefault(), m.BauakteId, m.ContactId, m.Body != string.Empty))
            .ToListAsync(cancellationToken);
        int Of(MailStatus s) => counts.GetValueOrDefault(s);
        return TypedResults.Ok(new MailLogPage(items, only is { } one ? Of(one) : counts.Values.Sum(),
            new MailLogCounts(Of(MailStatus.Queued), Of(MailStatus.Sent), Of(MailStatus.Failed), Of(MailStatus.Skipped))));
    }

    private static async Task<Ok<MailLogActionResult>> ActAsync(MailLogActionRequest request, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, TimeProvider clock,
        MailSignal signal, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToList();
        var now = clock.GetUtcNow();
        int done;
        if (request.Action == MailLogAction.Delete)
        {
            done = await db.Set<MailLogEntry>().Where(m => ids.Contains(m.Id) && m.Status != MailStatus.Queued).ExecuteDeleteAsync(cancellationToken);
        }
        else
        {
            var entries = await db.Set<MailLogEntry>().Where(m => ids.Contains(m.Id)).ToListAsync(cancellationToken);
            done = request.Action == MailLogAction.Retry ? entries.Count(m => m.SendNow(now)) : entries.Count(m => m.Cancel());
        }

        if (done > 0)
        {
            audit.Record($"mail.log.{request.Action.ToString().ToLowerInvariant()}", user.UserId, "mail_log", null,
                new Dictionary<string, string?> { ["count"] = done.ToString(CultureInfo.InvariantCulture) });
        }

        await db.SaveChangesAsync(cancellationToken);
        if (request.Action == MailLogAction.Retry)
        {
            signal.Wake();
        }

        return TypedResults.Ok(new MailLogActionResult(done, ids.Count - done));
    }

    private static async Task<Ok<MailLogActionResult>> CleanupAsync(MailLogCleanupRequest request, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var before = clock.GetUtcNow().AddDays(-request.OlderThanDays);
        var deleted = await db.Set<MailLogEntry>().Where(m => m.CreatedAt < before && m.Status != MailStatus.Queued).ExecuteDeleteAsync(cancellationToken);
        audit.Record("mail.log.cleanup", user.UserId, "mail_log", null, new Dictionary<string, string?>
        {
            ["count"] = deleted.ToString(CultureInfo.InvariantCulture), ["days"] = request.OlderThanDays.ToString(CultureInfo.InvariantCulture),
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new MailLogActionResult(deleted, 0));
    }
}
