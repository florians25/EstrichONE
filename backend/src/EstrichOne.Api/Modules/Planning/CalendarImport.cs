using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

public enum CalendarImportStatus
{
    /// <summary>Neu, wird angelegt.</summary>
    New,

    /// <summary>Schon vorhanden (gleiche UID), mit Änderungen: wird aktualisiert.</summary>
    Update,

    /// <summary>Schon vorhanden und unverändert (Dublette): wird übersprungen.</summary>
    Unchanged,

    /// <summary>Abgesagt oder nicht lesbar: wird übersprungen.</summary>
    Skipped,
}

public sealed record CalendarImportItem(string Uid, string Title, DateTime Start, DateTime End, bool AllDay, string? Recurrence, string? Location,
    CalendarImportStatus Status, string? Warning, Guid? ExistingEventId);

/// <param name="Name">Name des Kalenders in der Datei (X-WR-CALNAME), z. B. aus dem Export von Google Kalender.</param>
public sealed record CalendarImportPreview(string? Name, int New, int Update, int Unchanged, int Skipped, IReadOnlyList<CalendarImportItem> Items,
    IReadOnlyList<string> Warnings);

/// <param name="Content">Inhalt der .ics-Datei (Text, höchstens 10 MB).</param>
/// <param name="Uids">Nur diese Termine übernehmen (ohne Angabe: alle neuen und geänderten).</param>
/// <param name="UpdateExisting">Vorhandene Termine (gleiche UID) aktualisieren; sonst nur neue anlegen.</param>
public sealed record CalendarImportRequest([property: Required] string Content, IReadOnlyList<string>? Uids = null, bool UpdateExisting = true);

public sealed record CalendarImportResult(int Created, int Updated, int Unchanged, int Skipped, IReadOnlyList<string> Warnings);

/// <summary>
/// Termine aus iCalendar übernehmen (Export aus Google Kalender, Apple Kalender, Outlook) und für den Abgleich mit Google
/// Kalender. Dubletten erkennt die UID je Zielkalender; abweichende Vorkommen einer Serie (RECURRENCE-ID) werden als
/// herausgelöste Termine angelegt und in der Serie ausgelassen.
/// </summary>
public static class CalendarImporter
{
    public const int MaxEvents = 5000;

    public static string Key(IcsEvent e) => e.RecurrenceId is { } day ? $"{e.Uid}#{day:yyyyMMdd}" : e.Uid;

    public static string? Describe(IcsRecurrence? rule) => rule is null ? null : rule.Frequency switch
    {
        RecurrenceFrequency.Daily => rule.Interval == 1 ? "täglich" : $"alle {rule.Interval} Tage",
        RecurrenceFrequency.Weekly => (rule.Interval == 1 ? "wöchentlich" : $"alle {rule.Interval} Wochen")
            + (rule.Weekdays.Count > 0 ? $" ({string.Join(", ", rule.Weekdays.OrderBy(d => ((int)d + 6) % 7).Select(d => System.Globalization.CultureInfo.GetCultureInfo("de-DE").DateTimeFormat.GetAbbreviatedDayName(d)))})" : string.Empty),
        RecurrenceFrequency.Monthly => rule.Interval == 1 ? "monatlich" : $"alle {rule.Interval} Monate",
        RecurrenceFrequency.Yearly => rule.Interval == 1 ? "jährlich" : $"alle {rule.Interval} Jahre",
        _ => null,
    };

    private static bool Same(CalendarEvent existing, IcsEvent e) =>
        existing.Title == e.Title && existing.Start == e.Start && existing.End == e.End && existing.AllDay == e.AllDay
        && (existing.Location ?? string.Empty) == (e.Location ?? string.Empty) && (existing.Description ?? string.Empty) == (e.Description ?? string.Empty)
        && existing.Frequency == (e.Recurrence?.Frequency ?? RecurrenceFrequency.None)
        && (e.Recurrence is null || (existing.Interval == e.Recurrence.Interval && existing.Until == e.Recurrence.Until && existing.Count == e.Recurrence.Count))
        && existing.ExceptionDates.Order().SequenceEqual(e.ExceptionDates.Order());

    public static async Task<CalendarImportPreview> PreviewAsync(EstrichOneDbContext db, Guid calendarId, IcsCalendar file, CancellationToken cancellationToken)
    {
        var uids = file.Events.Select(Key).Distinct().ToList();
        var existing = await db.Set<CalendarEvent>().AsNoTracking().Where(e => e.CalendarId == calendarId && e.ICalUid != null && uids.Contains(e.ICalUid))
            .ToDictionaryAsync(e => e.ICalUid!, cancellationToken);
        var items = new List<CalendarImportItem>();
        foreach (var e in file.Events.Take(MaxEvents))
        {
            var key = Key(e);
            var found = existing.GetValueOrDefault(key);
            var status = e.Cancelled ? CalendarImportStatus.Skipped
                : found is null ? CalendarImportStatus.New
                : Same(found, e) ? CalendarImportStatus.Unchanged : CalendarImportStatus.Update;
            items.Add(new CalendarImportItem(key, e.Title, e.Start, e.End, e.AllDay, Describe(e.Recurrence), e.Location, status,
                e.Cancelled ? "Abgesagt" : e.Warning, found?.Id));
        }

        var warnings = file.Warnings.ToList();
        if (file.Events.Count > MaxEvents)
        {
            warnings.Add($"Die Datei enthält {file.Events.Count} Termine; übernommen werden höchstens {MaxEvents}.");
        }

        return new CalendarImportPreview(file.Name, items.Count(i => i.Status == CalendarImportStatus.New), items.Count(i => i.Status == CalendarImportStatus.Update),
            items.Count(i => i.Status == CalendarImportStatus.Unchanged), items.Count(i => i.Status == CalendarImportStatus.Skipped),
            items.OrderBy(i => i.Start).ToList(), warnings);
    }

    /// <summary>Übernimmt Termine in den Kalender (speichert noch nicht). Liefert angelegte und geänderte Termine.</summary>
    /// <param name="deleteCancelled">Abgesagte Termine (STATUS:CANCELLED) löschen, falls vorhanden (Google-Abgleich).</param>
    public static async Task<(int Created, int Updated, int Unchanged, int Skipped, List<string> Warnings, List<CalendarEvent> Changed)> ApplyAsync(
        EstrichOneDbContext db, Guid calendarId, Guid userId, IReadOnlyList<IcsEvent> events, ISet<string>? only, bool updateExisting,
        CancellationToken cancellationToken, bool deleteCancelled = false, Func<IcsEvent, CalendarEvent, bool>? keepLocal = null)
    {
        var keys = events.Select(Key).Distinct().ToList();
        var masterUids = events.Where(e => e.RecurrenceId is not null).Select(e => e.Uid).Distinct().ToList();
        var existing = await db.Set<CalendarEvent>().Where(e => e.CalendarId == calendarId && e.ICalUid != null
                && (keys.Contains(e.ICalUid) || masterUids.Contains(e.ICalUid)))
            .ToDictionaryAsync(e => e.ICalUid!, cancellationToken);
        int created = 0, updated = 0, unchanged = 0, skipped = 0;
        var warnings = new List<string>();
        var changed = new List<CalendarEvent>();

        // Serien zuerst, damit abweichende Vorkommen ihre Serie finden.
        foreach (var e in events.Take(MaxEvents).OrderBy(e => e.RecurrenceId is null ? 0 : 1))
        {
            var key = Key(e);
            if (only is not null && !only.Contains(key))
            {
                continue;
            }

            var found = existing.GetValueOrDefault(key);
            if (e.Cancelled)
            {
                if (e.RecurrenceId is { } cancelledDay && existing.GetValueOrDefault(e.Uid) is { } master && master.IsRecurring)
                {
                    master.Skip(cancelledDay);
                }

                if (found is not null && deleteCancelled)
                {
                    db.Remove(found);
                    existing.Remove(key);
                    updated++;
                }
                else
                {
                    skipped++;
                }

                continue;
            }

            if (found is not null && (Same(found, e) || !updateExisting || (keepLocal?.Invoke(e, found) ?? false)))
            {
                unchanged++;
                continue;
            }

            try
            {
                var item = found;
                if (item is null)
                {
                    item = CalendarEvent.Create(Guid.CreateVersion7(), calendarId, userId);
                    item.ICalUid = key;
                    db.Add(item);
                    existing[key] = item;
                }

                item.Update(calendarId, e.Title, e.Location, e.Description, found?.Kind ?? CalendarEventKind.Appointment, found?.Color, e.AllDay, e.Start, e.End,
                    found?.ParticipantUserIds ?? [], found?.CrewIds ?? [], found?.BauakteId);
                if (e.Recurrence is { } rule && e.RecurrenceId is null)
                {
                    try
                    {
                        item.Repeat(rule.Frequency, rule.Interval, rule.Weekdays, rule.Until, rule.Count);
                    }
                    catch (ArgumentException exception)
                    {
                        item.Repeat(RecurrenceFrequency.None, 1, [], null, null);
                        warnings.Add($"„{e.Title}“: {exception.Message} Nur der erste Termin wurde übernommen.");
                    }

                    foreach (var day in e.ExceptionDates)
                    {
                        item.Skip(day);
                    }
                }
                else
                {
                    item.Repeat(RecurrenceFrequency.None, 1, [], null, null);
                }

                if (e.RecurrenceId is { } occurrence && existing.GetValueOrDefault(e.Uid) is { } series)
                {
                    series.Skip(occurrence);
                    item.DetachFrom(series.Id);
                }

                item.UpdatedByUserId = userId;
                changed.Add(item);
                if (found is null)
                {
                    created++;
                }
                else
                {
                    updated++;
                }

                if (e.Warning is not null)
                {
                    warnings.Add($"„{e.Title}“: {e.Warning}");
                }
            }
            catch (ArgumentException exception)
            {
                skipped++;
                warnings.Add($"„{e.Title}“ übersprungen: {exception.Message}");
                if (found is null && existing.GetValueOrDefault(key) is { } added && db.Entry(added).State == EntityState.Added)
                {
                    db.Entry(added).State = EntityState.Detached;
                    existing.Remove(key);
                }
            }
        }

        return (created, updated, unchanged, skipped, warnings.Distinct().Take(50).ToList(), changed);
    }
}

internal static class CalendarImportEndpoints
{
    public const int MaxContentLength = 10 * 1024 * 1024;

    public static void Map(RouteGroupBuilder calendar)
    {
        calendar.MapPost("/calendars/{id:guid}/import/preview", PreviewAsync).WithName("PreviewCalendarImport")
            .WithSummary("iCalendar-Datei (z. B. Export aus Google Kalender) prüfen: neue, geänderte und doppelte Termine (gleiche UID)")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarRead);
        calendar.MapPost("/calendars/{id:guid}/import", ImportAsync).WithName("ImportCalendar")
            .WithSummary("Termine aus einer iCalendar-Datei in den Kalender übernehmen (Dubletten nach UID werden übersprungen oder aktualisiert)")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarRead);
    }

    private static async Task<(Calendar? Calendar, ProblemHttpResult? Problem)> TargetAsync(Guid id, string content, CalendarService service,
        EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var calendar = await db.Set<Calendar>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        var access = calendar is null ? CalendarAccess.None : await service.AccessAsync(calendar, cancellationToken);
        if (calendar is null || access == CalendarAccess.None)
        {
            return (null, CalendarEndpoints.NotFound("Kalender nicht gefunden"));
        }

        if (access < CalendarAccess.Edit)
        {
            return (null, CalendarEndpoints.Forbidden("In diesen Kalender dürfen Sie keine Termine übernehmen."));
        }

        if (string.IsNullOrWhiteSpace(content) || content.Length > MaxContentLength)
        {
            return (null, CalendarEndpoints.Validation("Bitte eine iCalendar-Datei (.ics) bis 10 MB wählen."));
        }

        return (calendar, null);
    }

    private static async Task<Results<Ok<CalendarImportPreview>, ProblemHttpResult>> PreviewAsync(
        Guid id, CalendarImportRequest request, CalendarService service, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var (calendar, problem) = await TargetAsync(id, request.Content, service, db, cancellationToken);
        if (problem is not null)
        {
            return problem;
        }

        var file = ICalendarFormat.Parse(request.Content);
        if (file.Events.Count == 0)
        {
            return CalendarEndpoints.Validation((file.Warnings.Count > 0 ? file.Warnings[0] : null) ?? "Die Datei enthält keine Termine.");
        }

        return TypedResults.Ok(await CalendarImporter.PreviewAsync(db, calendar!.Id, file, cancellationToken));
    }

    private static async Task<Results<Ok<CalendarImportResult>, ProblemHttpResult>> ImportAsync(
        Guid id, CalendarImportRequest request, CalendarService service, EstrichOneDbContext db, IAuditLog audit, CalendarHub hub,
        CancellationToken cancellationToken)
    {
        var (calendar, problem) = await TargetAsync(id, request.Content, service, db, cancellationToken);
        if (problem is not null)
        {
            return problem;
        }

        var file = ICalendarFormat.Parse(request.Content);
        if (file.Events.Count == 0)
        {
            return CalendarEndpoints.Validation((file.Warnings.Count > 0 ? file.Warnings[0] : null) ?? "Die Datei enthält keine Termine.");
        }

        var only = request.Uids is null ? null : new HashSet<string>(request.Uids, StringComparer.Ordinal);
        var (created, updated, unchanged, skipped, warnings, _) = await CalendarImporter.ApplyAsync(db, calendar!.Id, service.UserId, file.Events, only,
            request.UpdateExisting, cancellationToken);
        audit.Record("calendar.imported", service.UserId, "calendar", calendar.Id.ToString(), new Dictionary<string, string?>
        {
            ["created"] = created.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["updated"] = updated.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        await db.SaveChangesAsync(cancellationToken);
        hub.Publish(new CalendarChange("calendar", calendar.Id));
        return TypedResults.Ok(new CalendarImportResult(created, updated, unchanged, skipped, [.. file.Warnings, .. warnings]));
    }
}
