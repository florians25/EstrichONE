using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <param name="CanEdit">Termine anlegen und ändern (Zugriff mindestens „bearbeiten“).</param>
/// <param name="Access">Eigener Zugriff: lesen, bearbeiten oder verwalten (Name, Farbe, Freigaben, löschen).</param>
/// <param name="Hidden">Vom Benutzer ausgeblendet (gilt auf allen seinen Geräten).</param>
/// <param name="DisplayColor">Farbe für den Benutzer: eigene Farbe oder die des Kalenders.</param>
/// <param name="OwnerName">Besitzer bei persönlichen Kalendern.</param>
/// <param name="Restricted">Nur für Freigegebene sichtbar.</param>
/// <param name="ShareCount">Anzahl der Freigaben.</param>
/// <param name="IsPrivate">Privat: nur der Besitzer sieht den Kalender. Sonst sehen ihn alle (persönliche Kalender nur lesen).</param>
public sealed record CalendarResponse(
    Guid Id, string Name, string? Description, string Color, CalendarKind Kind, Guid? OwnerUserId, int SortOrder, bool IsActive, bool CanEdit, long Version,
    CalendarAccess Access = CalendarAccess.Read, bool Hidden = false, string? DisplayColor = null, string? OwnerName = null, Guid? CrewId = null,
    Guid? ResourceId = null, bool Restricted = false, int ShareCount = 0, bool IsPrivate = false);

/// <param name="CrewId">Nur bei Art <c>crew</c>: die Kolonne.</param>
/// <param name="ResourceId">Nur bei Art <c>resource</c>: Fahrzeug oder Gerät.</param>
/// <param name="Restricted">Gemeinsame Kalender nur für Freigegebene sichtbar.</param>
/// <param name="IsPrivate">Nur bei persönlichen Kalendern: privat, nur der Besitzer sieht ihn (Vorgabe: für alle sichtbar).</param>
public sealed record SaveCalendarRequest(
    [property: Required, MaxLength(100)] string Name, [property: MaxLength(500)] string? Description, [property: Required, MaxLength(7)] string Color,
    CalendarKind Kind = CalendarKind.Shared, int SortOrder = 0, bool IsActive = true, Guid? CrewId = null, Guid? ResourceId = null, bool Restricted = false,
    bool IsPrivate = false);

/// <param name="Weekdays">Nur bei wöchentlich; leer = Wochentag des ersten Termins.</param>
/// <param name="Until">Letzter möglicher Tag (einschließlich) oder leer.</param>
/// <param name="Count">Anzahl der Termine oder leer.</param>
public sealed record RecurrenceRule(RecurrenceFrequency Frequency, int Interval = 1, IReadOnlyList<DayOfWeek>? Weekdays = null, DateOnly? Until = null, int? Count = null);

public enum CalendarEditScope
{
    /// <summary>Ganze Serie (bzw. der einzelne Termin).</summary>
    Series,

    /// <summary>Nur dieses Vorkommen einer Serie (wird als eigener Termin herausgelöst).</summary>
    Occurrence,

    /// <summary>Dieses und alle folgenden Vorkommen (Serie wird geteilt).</summary>
    Following,
}

/// <param name="Start">Ortszeit (ohne Zeitzone), z. B. 2026-11-04T08:00:00; ganztägig: Tag 00:00.</param>
/// <param name="End">Exklusiv; ganztägig: Folgetag 00:00 nach dem letzten Tag.</param>
/// <param name="SeriesId">Beim Bearbeiten eines Vorkommens (<paramref name="Scope"/> Occurrence/Following): die Serie.</param>
/// <param name="OccurrenceDate">Das bearbeitete Vorkommen der Serie.</param>
/// <param name="ExternalAttendees">Externe Teilnehmer (E-Mail-Adressen).</param>
/// <param name="ReminderMinutes">Erinnerungen in Minuten vor Beginn (Push an die Apps), höchstens fünf. Leer (null) = unverändert bzw. keine.</param>
/// <param name="ExpectedVersion">Bekannte Version beim Ändern: weicht sie ab, antwortet der Server mit 409 VERSION_CONFLICT (parallel geändert).</param>
/// <param name="SendInvitations">Einladung mit iCalendar-Anhang an die externen Teilnehmer senden (ausdrücklich, über das E-Mail-Konto der Firma; nur mit eingeschalteten Einladungen und Zusagen).</param>
/// <param name="CategoryId">Kategorie mit Farbe (leer: keine).</param>
/// <param name="DescriptionHtml">Beschreibung mit einfacher Formatierung (wird bereinigt); ersetzt dann <paramref name="Description"/>.
/// Leer (null): <paramref name="Description"/> gilt als reiner Text; ist er unverändert, bleibt die Formatierung erhalten.</param>
/// <param name="AttachmentFileIds">Anhänge (höchstens drei): eigene, vorher hochgeladene Dateien ohne Bauakte (POST /files) oder schon
/// angehängte Dateien. Leer (null) = unverändert.</param>
/// <param name="ShowAs">Beschäftigt oder frei (null = unverändert, neu: beschäftigt).</param>
/// <param name="Visibility">Privat: andere ohne Bearbeitungsrecht sehen nur „Beschäftigt“ (null = unverändert, neu: Standard).</param>
public sealed record SaveCalendarEventRequest(
    Guid CalendarId, [property: Required, MaxLength(200)] string Title, [property: MaxLength(300)] string? Location,
    [property: MaxLength(4000)] string? Description, CalendarEventKind Kind, [property: MaxLength(7)] string? Color, bool AllDay,
    DateTime Start, DateTime End, IReadOnlyList<Guid>? ParticipantUserIds = null, IReadOnlyList<Guid>? CrewIds = null, Guid? BauakteId = null,
    RecurrenceRule? Recurrence = null, Guid? SeriesId = null, DateOnly? OccurrenceDate = null, CalendarEditScope Scope = CalendarEditScope.Series,
    IReadOnlyList<string>? ExternalAttendees = null, IReadOnlyList<int>? ReminderMinutes = null, long? ExpectedVersion = null, bool SendInvitations = false,
    Guid? CategoryId = null, [property: MaxLength(16000)] string? DescriptionHtml = null, IReadOnlyList<Guid>? AttachmentFileIds = null,
    CalendarShowAs? ShowAs = null, CalendarVisibility? Visibility = null);

/// <summary>Anhang eines Termins (Inhalt über <c>GET /files/{id}/content</c>).</summary>
public sealed record CalendarAttachment(Guid Id, string FileName, string ContentType, long SizeBytes);

/// <summary>Termin verschieben oder Dauer ändern (Ziehen im Kalender).</summary>
public sealed record MoveCalendarEventRequest(DateTime Start, DateTime End, bool AllDay, DateOnly? OccurrenceDate = null, CalendarEditScope Scope = CalendarEditScope.Series,
    long? ExpectedVersion = null);

/// <summary>Interner Teilnehmer mit Antwort.</summary>
public sealed record CalendarAttendee(Guid UserId, string Name, AttendeeResponse Response, DateTimeOffset? RespondedAt);

/// <param name="Attendees">Interne Teilnehmer mit Zu- oder Absage.</param>
/// <param name="MyResponse">Eigene Antwort, wenn eingeladen.</param>
/// <param name="Notice">Hinweis zum Speichern, z. B. ob die Einladung per E-Mail verschickt wurde.</param>
public sealed record CalendarEventDetail(
    Guid Id, Guid CalendarId, string Title, string? Location, string? Description, CalendarEventKind Kind, string? Color, bool AllDay,
    DateTime Start, DateTime End, IReadOnlyList<Guid> ParticipantUserIds, IReadOnlyList<Guid> CrewIds, Guid? BauakteId, RecurrenceRule Recurrence,
    IReadOnlyList<DateOnly> ExceptionDates, Guid? SeriesId, bool CanEdit, long Version,
    IReadOnlyList<CalendarAttendee>? Attendees = null, IReadOnlyList<string>? ExternalAttendees = null, IReadOnlyList<int>? ReminderMinutes = null,
    AttendeeResponse? MyResponse = null, PersonRef? CreatedBy = null, PersonRef? UpdatedBy = null, DateTimeOffset? UpdatedAt = null,
    string? CalendarName = null, string? CalendarColor = null, string? BauakteNumber = null, string? BauakteTitle = null, string? Notice = null,
    string? ICalUid = null, Guid? CategoryId = null, string? CategoryName = null, string? CategoryColor = null,
    string? DescriptionHtml = null, IReadOnlyList<CalendarAttachment>? Attachments = null, CalendarShowAs ShowAs = CalendarShowAs.Busy,
    CalendarVisibility Visibility = CalendarVisibility.Default, bool Masked = false);

public sealed record RespondCalendarEventRequest(AttendeeResponse Response, [property: MaxLength(300)] string? Comment = null);

/// <summary>Terminkalender: Kalender, Termine, Teilnehmer, Freigaben, Ebenen, Echtzeit.</summary>
internal static partial class CalendarEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        // Grundfunktionen auch für die Planung (Termine im Planungs-Cockpit und Kalender): Modul „Kalender“ oder „Disposition“.
        var group = api.MapGroup("/calendar").WithTags("Kalender").RequireModule(AppModules.Calendar, AppModules.Planning);
        group.MapGet("/calendars", ListCalendarsAsync).WithName("ListCalendars")
            .WithSummary("Kalender mit Zugriff (eigener persönlicher Kalender wird bei Bedarf angelegt), mit eigener Sichtbarkeit und Farbe")
            .RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);
        group.MapPut("/calendars/{id:guid}", SaveCalendarAsync).WithName("SaveCalendar")
            .WithSummary("Kalender anlegen oder ändern (persönlich: jeder; gemeinsam, Kolonne, Ressource: „Kalender verwalten“)")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);
        group.MapDelete("/calendars/{id:guid}", DeleteCalendarAsync).WithName("DeleteCalendar").WithSummary("Kalender mit allen Terminen löschen")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);

        group.MapGet("/events", ListEventsAsync).WithName("ListCalendarEvents")
            .WithSummary("Termine von bis (Ortszeit, höchstens 400 Tage), Serien aufgelöst; calendars = kommagetrennte Kalender-IDs")
            .ProducesProblem(StatusCodes.Status400BadRequest).RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);
        group.MapGet("/events/{id:guid}", GetEventAsync).WithName("GetCalendarEvent")
            .ProducesProblem(StatusCodes.Status404NotFound).RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);
        group.MapPut("/events/{id:guid}", SaveEventAsync).WithName("SaveCalendarEvent")
            .WithSummary("Termin anlegen oder ändern; bei Serien auch nur ein Vorkommen oder alle folgenden; mit expectedVersion 409 bei paralleler Änderung")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);
        group.MapPost("/events/{id:guid}/move", MoveEventAsync).WithName("MoveCalendarEvent")
            .WithSummary("Verschieben oder Dauer ändern (Ziehen); Serie, nur dieses Vorkommen oder alle folgenden")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);
        group.MapDelete("/events/{id:guid}", DeleteEventAsync).WithName("DeleteCalendarEvent")
            .WithSummary("Termin löschen; bei Serien mit occurrence (JJJJ-MM-TT) und scope nur dieses oder alle folgenden")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);

        // Ab hier nur mit Modul „Kalender“.
        var calendar = api.MapGroup("/calendar").WithTags("Kalender").RequireModule(AppModules.Calendar);
        calendar.MapPost("/events/{id:guid}/response", RespondAsync).WithName("RespondCalendarEvent")
            .WithSummary("Einladung zusagen, unter Vorbehalt annehmen oder absagen (nur eingeladene Teilnehmer)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).RequirePermission(Permissions.CalendarRead);
        calendar.MapGet("/search", SearchAsync).WithName("SearchCalendarEvents")
            .WithSummary("Termine suchen (Titel, Ort, Beschreibung) in allen sichtbaren Kalendern; Standard: 6 Monate zurück bis 12 Monate voraus")
            .ProducesProblem(StatusCodes.Status400BadRequest).RequirePermission(Permissions.CalendarRead);
        calendar.MapGet("/layers", LayersAsync).WithName("ListCalendarLayers")
            .WithSummary("Ebenen „Baustellenplanung“ und „Abwesenheiten“ mit eigener Sichtbarkeit, Farbe und Filter")
            .RequirePermission(Permissions.CalendarRead);
        calendar.MapPut("/preferences/{key}", SavePreferenceAsync).WithName("SaveCalendarPreference")
            .WithSummary("Kalender oder Ebene ein- oder ausblenden, eigene Farbe, Filter der Baustellenplanung (mine, all, crew:ID); gilt auf allen Geräten")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarRead);
        calendar.MapGet("/calendars/{id:guid}/shares", ListSharesAsync).WithName("ListCalendarShares")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.CalendarRead);
        calendar.MapPut("/calendars/{id:guid}/shares", SaveSharesAsync).WithName("SaveCalendarShares")
            .WithSummary("Freigaben ersetzen (Benutzer, Rolle oder Kolonne; lesen oder bearbeiten); nur Besitzer bzw. „Kalender verwalten“")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarRead);
        calendar.MapGet("/overlay", OverlayAsync).WithName("GetCalendarOverlay")
            .WithSummary("Baustellenplanung und Abwesenheiten als Kalenderebene (nur lesen); Filter aus den eigenen Einstellungen oder planning=mine|all|crew:ID")
            .ProducesProblem(StatusCodes.Status400BadRequest).RequirePermission(Permissions.CalendarRead);
        calendar.MapGet("/stream", StreamAsync).WithName("StreamCalendarChanges")
            .WithSummary("Echtzeit (Server-Sent Events): Änderungen mit IDs, Herzschlag alle 20 s, Ende nach 15 min (Client verbindet neu)")
            .Produces(StatusCodes.Status200OK, contentType: "text/event-stream").RequirePermission(Permissions.CalendarRead);

        CalendarCategoryEndpoints.Map(group);
        CalendarFeedEndpoints.Map(api, calendar);
        CalendarImportEndpoints.Map(calendar);
        CalendarUrlImport.Map(calendar);
    }

    internal static CalendarResponse ToResponse(Calendar c, CalendarAccess access, CalendarUserSetting? setting = null, string? ownerName = null, int shareCount = 0) =>
        new(c.Id, c.Name, c.Description, c.Color, c.Kind, c.OwnerUserId, c.SortOrder, c.IsActive, access >= CalendarAccess.Edit, c.Version,
            access, setting?.Hidden ?? false, setting?.Color ?? c.Color, ownerName, c.CrewId, c.ResourceId, c.Restricted, shareCount, c.IsPrivate);

    internal static RecurrenceRule RuleOf(CalendarEvent e) => new(e.Frequency, e.Interval, e.WeekdayList, e.Until, e.Count);

    private static async Task<CalendarEventDetail> DetailAsync(CalendarEvent e, Calendar calendar, CalendarAccess access, EstrichOneDbContext db,
        CalendarService service, CancellationToken cancellationToken, string? notice = null)
    {
        var userId = service.UserId;
        if (IsMasked(e, access, userId))
        {
            // Privater Termin: nur Zeit und „Beschäftigt“, keine Inhalte, Teilnehmer oder Anhänge.
            return new CalendarEventDetail(e.Id, e.CalendarId, PrivateTitle, null, null, CalendarEventKind.Other, null, e.AllDay, e.Start, e.End,
                [], [], null, RuleOf(e), e.ExceptionDates.Order().ToList(), e.SeriesId, false, e.Version, CalendarName: calendar.Name,
                CalendarColor: calendar.Color, ShowAs: e.ShowAs, Visibility: e.Visibility, Masked: true);
        }

        var attachments = await AttachmentsAsync(db, e.AttachmentFileIds, cancellationToken);
        var ids = e.ParticipantUserIds.Append(e.CreatedByUserId).Concat(e.UpdatedByUserId is { } u ? [u] : []).Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, cancellationToken);
        var responses = await db.Set<CalendarEventResponse>().AsNoTracking().Where(r => r.EventId == e.Id).ToDictionaryAsync(r => r.UserId, cancellationToken);
        var attendees = e.ParticipantUserIds.Select(id => new CalendarAttendee(id, names.GetValueOrDefault(id) ?? "Unbekannt",
                responses.TryGetValue(id, out var r) ? r.Status : AttendeeResponse.NeedsAction, responses.GetValueOrDefault(id)?.RespondedAt))
            .OrderBy(a => a.Name, StringComparer.CurrentCulture).ToList();
        var category = e.CategoryId is { } cid
            ? await db.Set<CalendarCategory>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == cid, cancellationToken)
            : null;
        var bauakte = e.BauakteId is { } bid
            ? await db.Set<Bauakte>().AsNoTracking().Where(b => b.Id == bid).Select(b => new { b.Number, b.Title }).SingleOrDefaultAsync(cancellationToken)
            : null;
        // Ohne Einladungen und Zusagen: Teilnehmer ohne Antwortstatus (gespeicherte Antworten bleiben erhalten).
        var invitations = await service.InvitationsEnabledAsync(cancellationToken);
        if (!invitations)
        {
            attendees = attendees.Select(a => a with { Response = AttendeeResponse.NeedsAction, RespondedAt = null }).ToList();
        }

        AttendeeResponse? mine = invitations && e.ParticipantUserIds.Contains(userId) ? responses.GetValueOrDefault(userId)?.Status ?? AttendeeResponse.NeedsAction : null;
        PersonRef? Person(Guid? id) => id is { } x ? new PersonRef(x, names.GetValueOrDefault(x) ?? "Unbekannt") : null;
        return new CalendarEventDetail(e.Id, e.CalendarId, e.Title, e.Location, e.Description, e.Kind, e.Color, e.AllDay, e.Start, e.End,
            e.ParticipantUserIds, e.CrewIds, e.BauakteId, RuleOf(e), e.ExceptionDates.Order().ToList(), e.SeriesId, access >= CalendarAccess.Edit,
            e.Version, attendees, e.ExternalAttendees, e.ReminderMinutes, mine, Person(e.CreatedByUserId), Person(e.UpdatedByUserId), e.UpdatedAt,
            calendar.Name, calendar.Color, bauakte?.Number, bauakte?.Title, notice, e.ICalUid, category?.Id, category?.Name, category?.Color,
            e.DescriptionHtml, attachments, e.ShowAs, e.Visibility);
    }

    /// <summary>Titel privater Termine für alle ohne Bearbeitungsrecht.</summary>
    internal const string PrivateTitle = "Beschäftigt";

    /// <summary>Privater Termin, den der Benutzer nur als „Beschäftigt“ sieht (kein Bearbeitungsrecht, nicht eingeladen).</summary>
    internal static bool IsMasked(CalendarEvent e, CalendarAccess access, Guid userId) =>
        e.Visibility == CalendarVisibility.Private && access < CalendarAccess.Edit && !e.ParticipantUserIds.Contains(userId);

    private sealed record AttachmentRow(Guid Id, string FileName, string ContentType, long SizeBytes);

    /// <summary>Anhänge in der gespeicherten Reihenfolge; gelöschte Dateien fallen weg.</summary>
    private static async Task<List<CalendarAttachment>> AttachmentsAsync(EstrichOneDbContext db, List<Guid> fileIds, CancellationToken cancellationToken)
    {
        if (fileIds.Count == 0)
        {
            return [];
        }

        var ids = fileIds.ToArray();
        var rows = await db.Database.SqlQuery<AttachmentRow>($"""
            SELECT id, original_name AS file_name, content_type, size_bytes
            FROM files WHERE id = ANY({ids}) AND deleted_at IS NULL
            """).ToDictionaryAsync(r => r.Id, cancellationToken);
        return ids.Where(rows.ContainsKey).Select(id => new CalendarAttachment(id, rows[id].FileName, rows[id].ContentType, rows[id].SizeBytes)).ToList();
    }

    /// <summary>
    /// Anhänge prüfen: höchstens drei; neu hinzugefügte Dateien müssen eigene Dateien ohne Bauakte sein. Schon am Termin (bzw. an
    /// der Serie) hängende oder an einem für den Benutzer lesbaren Termin hängende Dateien dürfen bleiben bzw. übernommen werden (Duplizieren).
    /// </summary>
    private static async Task<string?> AttachmentProblemAsync(IReadOnlyList<Guid> wanted, IReadOnlyCollection<Guid> existing, CalendarService service,
        EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var ids = wanted.Distinct().ToList();
        if (ids.Count > CalendarEvent.MaxAttachments)
        {
            return CalendarEvent.TooManyAttachments;
        }

        var added = ids.Except(existing).ToArray();
        if (added.Length == 0)
        {
            return null;
        }

        var userId = service.UserId;
        var own = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM files WHERE id = ANY({added}) AND bauakte_id IS NULL AND uploaded_by_user_id = {userId} AND deleted_at IS NULL
            """).ToListAsync(cancellationToken);
        var foreign = added.Except(own).ToList();
        foreach (var fileId in foreign)
        {
            if (!await CanReadAttachmentAsync(fileId, service, db, cancellationToken))
            {
                return "Anhänge müssen eigene Dateien ohne Bauakte sein.";
            }
        }

        return null;
    }

    /// <summary>Datei hängt an einem Termin, den der Benutzer mit Inhalt sehen darf (Kalenderrechte, privat, privater Termin).</summary>
    internal static async Task<bool> CanReadAttachmentAsync(Guid fileId, CalendarService service, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var eventIds = await db.Set<CalendarEvent>().AsNoTracking().Where(e => e.AttachmentFileIds.Contains(fileId)).Select(e => e.Id).Take(20)
            .ToListAsync(cancellationToken);
        foreach (var eventId in eventIds)
        {
            if (await service.FindReadableAsync(eventId, false, cancellationToken) is { } found && !IsMasked(found.Event, found.Access, service.UserId))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<Ok<List<CalendarResponse>>> ListCalendarsAsync(CalendarService service, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var calendars = await service.VisibleCalendarsAsync(true, cancellationToken);
        var userId = service.UserId;
        var settings = await db.Set<CalendarUserSetting>().AsNoTracking().Where(s => s.UserId == userId).ToDictionaryAsync(s => s.Key, cancellationToken);
        var owners = calendars.Select(c => c.Calendar.OwnerUserId).OfType<Guid>().Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => owners.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var ids = calendars.Select(c => c.Calendar.Id).ToList();
        var shareCounts = await db.Set<CalendarShare>().AsNoTracking().Where(s => ids.Contains(s.CalendarId)).GroupBy(s => s.CalendarId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        // Persönliche Kalender anderer sind für alle sichtbar, aber zunächst ausgeblendet (einblenden per Haken).
        return TypedResults.Ok(calendars.Select(c => ToResponse(c.Calendar, c.Access,
            settings.GetValueOrDefault(c.Calendar.Id.ToString()) ?? (c.Calendar.Kind == CalendarKind.Personal && c.Calendar.OwnerUserId != userId
                ? ForeignDefault(userId, c.Calendar.Id) : null),
            c.Calendar.OwnerUserId is { } o ? names.GetValueOrDefault(o) : null, shareCounts.GetValueOrDefault(c.Calendar.Id))).ToList());
    }

    private static CalendarUserSetting ForeignDefault(Guid userId, Guid calendarId)
    {
        var setting = CalendarUserSetting.Create(userId, calendarId.ToString());
        setting.Hidden = true;
        return setting;
    }

    private static async Task<Results<Ok<CalendarResponse>, ProblemHttpResult>> SaveCalendarAsync(
        Guid id, SaveCalendarRequest request, CalendarService service, EstrichOneDbContext db, IAuditLog audit, CalendarHub hub,
        CancellationToken cancellationToken)
    {
        try
        {
            var rights = await service.RightsAsync(cancellationToken);
            var calendar = await db.Set<Calendar>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
            var created = calendar is null;
            if (calendar is null)
            {
                calendar = Calendar.Create(id, request.Kind, request.Kind == CalendarKind.Personal ? service.UserId : null, request.Name, request.Color);
                if (request.Kind != CalendarKind.Personal && !rights.Admin)
                {
                    return Forbidden("Gemeinsame Kalender legt an, wer Kalender verwalten darf.");
                }

                db.Add(calendar);
            }
            else if (await service.AccessAsync(calendar, cancellationToken) < CalendarAccess.Manage)
            {
                return Forbidden("Diesen Kalender dürfen Sie nicht ändern.");
            }

            if (request.CrewId is { } crewId && !await db.Set<Crew>().AnyAsync(c => c.Id == crewId, cancellationToken))
            {
                return Validation("Die Kolonne gibt es nicht.");
            }

            if (request.ResourceId is { } resourceId && !await db.Set<Resource>().AnyAsync(r => r.Id == resourceId, cancellationToken))
            {
                return Validation("Das Fahrzeug oder Gerät gibt es nicht.");
            }

            calendar.Update(request.Name, request.Description, request.Color, request.SortOrder, request.IsActive);
            calendar.SetPrivate(calendar.Kind == CalendarKind.Personal && request.IsPrivate);
            if (calendar.IsPrivate && !created)
            {
                // Privat: bestehende Freigaben entfallen, niemand sonst sieht den Kalender.
                await db.Set<CalendarShare>().Where(s => s.CalendarId == calendar.Id).ExecuteDeleteAsync(cancellationToken);
                service.Reset();
            }

            calendar.Link(created ? request.CrewId : request.CrewId ?? calendar.CrewId, created ? request.ResourceId : request.ResourceId ?? calendar.ResourceId,
                request.Restricted);
            audit.Record(created ? "calendar.created" : "calendar.updated", service.UserId, "calendar", calendar.Id.ToString(),
                new Dictionary<string, string?> { ["name"] = calendar.Name, ["kind"] = calendar.Kind.ToString() });
            await db.SaveChangesAsync(cancellationToken);
            hub.Publish(new CalendarChange("calendar", calendar.Id), calendar.IsPrivate ? [service.UserId] : null);
            return TypedResults.Ok(ToResponse(calendar, await service.AccessAsync(calendar, cancellationToken)));
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteCalendarAsync(
        Guid id, CalendarService service, EstrichOneDbContext db, IAuditLog audit, CalendarHub hub, CancellationToken cancellationToken)
    {
        var calendar = await db.Set<Calendar>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        var access = calendar is null ? CalendarAccess.None : await service.AccessAsync(calendar, cancellationToken);
        if (calendar is null || access == CalendarAccess.None)
        {
            return NotFound("Kalender nicht gefunden");
        }

        if (access < CalendarAccess.Manage)
        {
            return Forbidden("Diesen Kalender dürfen Sie nicht löschen.");
        }

        if (calendar.Kind == CalendarKind.Shared && await db.Set<Calendar>().CountAsync(c => c.Kind == CalendarKind.Shared, cancellationToken) == 1)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Letzter gemeinsamer Kalender",
                detail: "Mindestens ein gemeinsamer Kalender muss bleiben.", extensions: new Dictionary<string, object?> { ["code"] = "LAST_SHARED_CALENDAR" });
        }

        if (calendar.Kind == CalendarKind.Personal && calendar.OwnerUserId == service.UserId
            && await db.Set<Calendar>().CountAsync(c => c.Kind == CalendarKind.Personal && c.OwnerUserId == service.UserId, cancellationToken) == 1)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Eigener Kalender",
                detail: "Ihr persönlicher Kalender bleibt erhalten. Sie können ihn ausblenden.", extensions: new Dictionary<string, object?> { ["code"] = "LAST_PERSONAL_CALENDAR" });
        }

        db.Remove(calendar);
        audit.Record("calendar.deleted", service.UserId, "calendar", calendar.Id.ToString(), new Dictionary<string, string?> { ["name"] = calendar.Name });
        await db.SaveChangesAsync(cancellationToken);
        hub.Publish(new CalendarChange("calendar", calendar.Id));
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<List<CalendarOccurrence>>, ProblemHttpResult>> ListEventsAsync(
        CalendarService service, CancellationToken cancellationToken, [FromQuery] string? from = null, [FromQuery] string? to = null,
        [FromQuery] string? calendars = null)
    {
        if (!PlanningService.TryParseDay(from, out var start) || !PlanningService.TryParseDay(to, out var end) || end < start
            || end.DayNumber - start.DayNumber > 400)
        {
            return InvalidRange("from und to im Format JJJJ-MM-TT, höchstens 400 Tage.");
        }

        var occurrences = await service.OccurrencesAsync(start.ToDateTime(TimeOnly.MinValue), end.AddDays(1).ToDateTime(TimeOnly.MinValue), Ids(calendars), false,
            cancellationToken);
        return TypedResults.Ok(occurrences);
    }

    internal static List<Guid>? Ids(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            return null;
        }

        var ids = new List<Guid>();
        foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Guid.TryParse(part, out var calendarId))
            {
                ids.Add(calendarId);
            }
        }

        return ids;
    }

    private static async Task<Results<Ok<List<CalendarOccurrence>>, ProblemHttpResult>> SearchAsync(
        CalendarService service, TimeProvider clock, CancellationToken cancellationToken, [FromQuery] string? q = null, [FromQuery] string? from = null,
        [FromQuery] string? to = null)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2 || q.Length > 100)
        {
            return InvalidRange("Suchbegriff mit 2 bis 100 Zeichen angeben.");
        }

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, ICalendarFormat.Berlin));
        var start = PlanningService.TryParseDay(from, out var f) ? f : today.AddMonths(-6);
        var end = PlanningService.TryParseDay(to, out var t) ? t : today.AddMonths(12);
        if (end < start || end.DayNumber - start.DayNumber > 800)
        {
            return InvalidRange("Zeitraum höchstens 800 Tage.");
        }

        var found = await service.OccurrencesAsync(start.ToDateTime(TimeOnly.MinValue), end.AddDays(1).ToDateTime(TimeOnly.MinValue), null, false,
            cancellationToken, search: q);
        return TypedResults.Ok(found.Take(200).ToList());
    }

    private static async Task<Results<Ok<CalendarEventDetail>, ProblemHttpResult>> GetEventAsync(Guid id, CalendarService service, EstrichOneDbContext db,
        CancellationToken cancellationToken)
    {
        var found = await service.FindReadableAsync(id, false, cancellationToken);
        return found is { } f ? TypedResults.Ok(await DetailAsync(f.Event, f.Calendar, f.Access, db, service, cancellationToken)) : NotFound("Termin nicht gefunden");
    }

    internal static async Task<Results<Ok<CalendarEventDetail>, ProblemHttpResult>> SaveEventAsync(
        Guid id, SaveCalendarEventRequest request, CalendarService service, EstrichOneDbContext db, IBauakteAccess bauakten,
        CalendarNotifications notifications, CancellationToken cancellationToken)
    {
        var target = await db.Set<Calendar>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == request.CalendarId, cancellationToken);
        var targetAccess = target is null ? CalendarAccess.None : await service.AccessAsync(target, cancellationToken);
        if (target is null || targetAccess == CalendarAccess.None)
        {
            return Validation("Bitte einen Kalender wählen.");
        }

        if (targetAccess < CalendarAccess.Edit)
        {
            return Forbidden("In diesem Kalender dürfen Sie keine Termine eintragen.");
        }

        if (request.BauakteId is { } bauakteId && !await bauakten.CanReadAsync(bauakteId, cancellationToken))
        {
            return Validation("Die Bauakte gibt es nicht oder sie ist für Sie nicht sichtbar.");
        }

        var users = (request.ParticipantUserIds ?? []).Distinct().ToList();
        var crews = (request.CrewIds ?? []).Distinct().ToList();
        if (await db.Set<User>().CountAsync(u => users.Contains(u.Id) && !u.IsPortalUser, cancellationToken) != users.Count
            || await db.Set<Crew>().CountAsync(c => crews.Contains(c.Id), cancellationToken) != crews.Count)
        {
            return Validation("Unbekannte Teilnehmer oder Kolonnen.");
        }

        if (request.CategoryId is { } categoryId && !await db.Set<CalendarCategory>().AnyAsync(c => c.Id == categoryId, cancellationToken))
        {
            return Validation("Die Kategorie gibt es nicht.");
        }

        try
        {
            var item = await db.Set<CalendarEvent>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
            CalendarEvent? before = null;
            var created = item is null;
            if (item is null && request.SeriesId is { } seriesId && request.OccurrenceDate is { } occurrence && request.Scope != CalendarEditScope.Series)
            {
                // Ein Vorkommen bzw. alle folgenden einer Serie bearbeiten: Serie anpassen, neuer Termin mit der gewünschten ID.
                var found = await service.FindReadableAsync(seriesId, true, cancellationToken);
                if (found is not { } series || !series.Event.IsRecurring)
                {
                    return NotFound("Terminserie nicht gefunden");
                }

                if (series.Access < CalendarAccess.Edit)
                {
                    return Forbidden("Diesen Termin dürfen Sie nicht ändern.");
                }

                if (request.ExpectedVersion is { } expected && expected != series.Event.Version)
                {
                    return VersionConflict(series.Event.Version);
                }

                // Stand des bearbeiteten Vorkommens (für Benachrichtigungen: nur echte Änderungen melden, keine neue Einladung).
                before = OccurrenceSnapshot(series.Event, occurrence);
                if (request.Scope == CalendarEditScope.Occurrence)
                {
                    series.Event.Skip(occurrence);
                }
                else if (series.Event.FirstStart() is not { } first || occurrence <= DateOnly.FromDateTime(first))
                {
                    // „Dieses und alle folgenden“ ab dem ersten Vorkommen: die neue Serie ersetzt die alte ganz (sonst bliebe eine
                    // leere Serie, die Abonnements trotzdem mit dem ersten Termin zeigen).
                    db.Remove(series.Event);
                }
                else
                {
                    series.Event.EndBefore(occurrence);
                }

                series.Event.UpdatedByUserId = service.UserId;
                item = CalendarEvent.Create(id, request.CalendarId, service.UserId);
                item.DetachFrom(seriesId);
                db.Add(item);
                item.Update(request.CalendarId, request.Title, request.Location, request.Description, request.Kind, request.Color, request.AllDay,
                    request.Start, request.End, users, crews, request.BauakteId);
                var rule = request.Scope == CalendarEditScope.Following ? request.Recurrence ?? RuleOf(series.Event) : new RecurrenceRule(RecurrenceFrequency.None);
                item.Repeat(rule.Frequency, rule.Interval, rule.Weekdays ?? [], rule.Until, rule.Count);
                item.Extras(request.ExternalAttendees ?? series.Event.ExternalAttendees, request.ReminderMinutes ?? series.Event.ReminderMinutes);
                item.SetCategory(request.CategoryId);
                item.ICalUid = series.Event.ICalUid is { } uid ? $"{uid}#{occurrence:yyyyMMdd}" : null;
                if (await ContentAsync(item, request, series.Event, service, db, cancellationToken) is { } problem)
                {
                    return Validation(problem);
                }
            }
            else
            {
                if (item is null)
                {
                    item = CalendarEvent.Create(id, request.CalendarId, service.UserId);
                    db.Add(item);
                }
                else
                {
                    var current = await db.Set<Calendar>().AsNoTracking().SingleAsync(c => c.Id == item.CalendarId, cancellationToken);
                    if (await service.AccessAsync(current, cancellationToken) < CalendarAccess.Edit)
                    {
                        return Forbidden("Diesen Termin dürfen Sie nicht ändern.");
                    }

                    if (request.ExpectedVersion is { } expected && expected != item.Version)
                    {
                        return VersionConflict(item.Version);
                    }

                    before = Snapshot(item);
                }

                var previous = created ? null : Snapshot(item);
                item.Update(request.CalendarId, request.Title, request.Location, request.Description, request.Kind, request.Color, request.AllDay,
                    request.Start, request.End, users, crews, request.BauakteId);
                var rule = request.Recurrence ?? new RecurrenceRule(RecurrenceFrequency.None);
                item.Repeat(rule.Frequency, rule.Interval, rule.Weekdays ?? [], rule.Until, rule.Count);
                item.Extras(request.ExternalAttendees ?? (created ? [] : item.ExternalAttendees), request.ReminderMinutes ?? (created ? [] : item.ReminderMinutes));
                item.SetCategory(request.CategoryId);
                if (await ContentAsync(item, request, previous, service, db, cancellationToken) is { } problem)
                {
                    return Validation(problem);
                }
            }

            item.UpdatedByUserId = service.UserId;
            notifications.Audit(created ? "calendar.event.created" : "calendar.event.updated", item);
            await db.SaveChangesAsync(cancellationToken);
            var notice = await notifications.AfterSaveAsync(item, before, target, request.SendInvitations, cancellationToken);
            return TypedResults.Ok(await DetailAsync(item, target, targetAccess, db, service, cancellationToken, notice));
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return VersionConflict(null);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Derselbe neue Termin zweimal gleichzeitig gesendet (doppeltes Tippen, Wiederholung nach Zeitüberschreitung).
            return VersionConflict(null);
        }
    }

    internal static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation };

    /// <summary>Ein Vorkommen einer Serie als einzelner Termin (Stand vor dem Herauslösen, für Benachrichtigungen).</summary>
    private static CalendarEvent OccurrenceSnapshot(CalendarEvent series, DateOnly occurrence)
    {
        var copy = Snapshot(series);
        var start = occurrence.ToDateTime(TimeOnly.FromTimeSpan(series.Start.TimeOfDay));
        copy.Reschedule(series.AllDay, start, start + series.Duration);
        return copy;
    }

    /// <summary>Stand vor der Änderung (für Benachrichtigungen: verschoben, neu eingeladen, ausgeladen).</summary>
    private static CalendarEvent Snapshot(CalendarEvent item)
    {
        var copy = CalendarEvent.Create(item.Id, item.CalendarId, item.CreatedByUserId);
        copy.Update(item.CalendarId, item.Title, item.Location, item.Description, item.Kind, item.Color, item.AllDay, item.Start, item.End,
            item.ParticipantUserIds.ToList(), item.CrewIds.ToList(), item.BauakteId);
        if (item.DescriptionHtml is { } html)
        {
            copy.Describe(html);
        }

        copy.Attach(item.AttachmentFileIds);
        copy.Availability(item.ShowAs, item.Visibility);
        return copy;
    }

    /// <summary>
    /// Formatierte Beschreibung, Anhänge sowie „Beschäftigt/Frei“ und Sichtbarkeit übernehmen. <paramref name="previous"/>: bisheriger Stand
    /// (bzw. die Serie beim Herauslösen eines Vorkommens), leer bei neuen Terminen. Liefert eine Fehlermeldung oder <c>null</c>.
    /// </summary>
    private static async Task<string?> ContentAsync(CalendarEvent item, SaveCalendarEventRequest request, CalendarEvent? previous, CalendarService service,
        EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (request.DescriptionHtml is not null)
        {
            item.Describe(request.DescriptionHtml);
        }
        else if (previous?.DescriptionHtml is { } html && string.Equals(previous.Description, item.Description, StringComparison.Ordinal))
        {
            // Nur reiner Text geschickt (z. B. aus der App), aber unverändert: Formatierung bleibt erhalten.
            item.Describe(html);
        }
        else
        {
            item.ClearFormatting();
        }

        var existing = previous?.AttachmentFileIds ?? [];
        if (request.AttachmentFileIds is { } wanted)
        {
            if (await AttachmentProblemAsync(wanted, existing, service, db, cancellationToken) is { } problem)
            {
                return problem;
            }

            item.Attach(wanted);
        }
        else
        {
            item.Attach(existing);
        }

        item.Availability(request.ShowAs ?? previous?.ShowAs ?? CalendarShowAs.Busy, request.Visibility ?? previous?.Visibility ?? CalendarVisibility.Default);
        return null;
    }

    private static async Task<Results<Ok<CalendarEventDetail>, ProblemHttpResult>> MoveEventAsync(
        Guid id, MoveCalendarEventRequest request, CalendarService service, EstrichOneDbContext db, CalendarNotifications notifications,
        CancellationToken cancellationToken)
    {
        var found = await service.FindReadableAsync(id, true, cancellationToken);
        if (found is not { } f)
        {
            return NotFound("Termin nicht gefunden");
        }

        if (f.Access < CalendarAccess.Edit)
        {
            return Forbidden("Diesen Termin dürfen Sie nicht ändern.");
        }

        var item = f.Event;
        if (request.ExpectedVersion is { } expected && expected != item.Version)
        {
            return VersionConflict(item.Version);
        }

        var before = Snapshot(item);
        try
        {
            // „Dieses und alle folgenden“ ab dem ersten Vorkommen ist die ganze Serie (keine leere Restserie).
            var fromFirst = request.Scope == CalendarEditScope.Following && request.OccurrenceDate is { } picked
                && (item.FirstStart() is not { } first || picked <= DateOnly.FromDateTime(first));
            if (!item.IsRecurring || request.Scope == CalendarEditScope.Series || request.OccurrenceDate is null || fromFirst)
            {
                if (item.IsRecurring && request.OccurrenceDate is { } day)
                {
                    // Ganze Serie um die Verschiebung des gezogenen Vorkommens verschieben; ausgelassene Tage wandern mit.
                    var occurrenceStart = day.ToDateTime(TimeOnly.FromTimeSpan(item.Start.TimeOfDay));
                    var shift = request.Start - occurrenceStart;
                    var oldDay = item.Start.Date;
                    item.Reschedule(request.AllDay, item.Start + shift, item.Start + shift + (request.End - request.Start));
                    item.ShiftExceptions((item.Start.Date - oldDay).Days);
                }
                else
                {
                    item.Reschedule(request.AllDay, request.Start, request.End);
                }

                item.UpdatedByUserId = service.UserId;
                notifications.Audit("calendar.event.moved", item);
                await db.SaveChangesAsync(cancellationToken);
                await notifications.AfterSaveAsync(item, before, f.Calendar, false, cancellationToken);
                return TypedResults.Ok(await DetailAsync(item, f.Calendar, f.Access, db, service, cancellationToken));
            }

            var occurrence = request.OccurrenceDate.Value;
            before = OccurrenceSnapshot(item, occurrence);
            var copy = CalendarEvent.Create(Guid.CreateVersion7(), item.CalendarId, service.UserId);
            copy.Update(item.CalendarId, item.Title, item.Location, item.Description, item.Kind, item.Color, request.AllDay, request.Start, request.End,
                item.ParticipantUserIds, item.CrewIds, item.BauakteId);
            copy.Extras(item.ExternalAttendees, item.ReminderMinutes);
            copy.SetCategory(item.CategoryId);
            if (item.DescriptionHtml is { } html)
            {
                copy.Describe(html);
            }

            copy.Attach(item.AttachmentFileIds);
            copy.Availability(item.ShowAs, item.Visibility);
            copy.DetachFrom(item.Id);
            copy.UpdatedByUserId = service.UserId;
            if (request.Scope == CalendarEditScope.Occurrence)
            {
                item.Skip(occurrence);
            }
            else
            {
                var remaining = item.Count is { } count ? Math.Max(1, count - item.CountBefore(occurrence)) : (int?)null;
                copy.Repeat(item.Frequency, item.Interval, ShiftWeekdays(item, request.Start.Date - occurrence.ToDateTime(TimeOnly.MinValue)), item.Until, remaining);
                item.EndBefore(occurrence);
            }

            item.UpdatedByUserId = service.UserId;
            db.Add(copy);
            notifications.Audit("calendar.event.moved", copy);
            await db.SaveChangesAsync(cancellationToken);
            await notifications.AfterSaveAsync(copy, before, f.Calendar, false, cancellationToken);
            return TypedResults.Ok(await DetailAsync(copy, f.Calendar, f.Access, db, service, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return VersionConflict(null);
        }
    }

    /// <summary>Bei „alle folgenden“ auf einen anderen Wochentag gezogen: Wochentage mitverschieben.</summary>
    private static List<DayOfWeek> ShiftWeekdays(CalendarEvent series, TimeSpan shift) =>
        series.WeekdayList.Select(d => (DayOfWeek)((((int)d + (int)Math.Round(shift.TotalDays)) % 7 + 7) % 7)).ToList();

    internal static async Task<Results<NoContent, ProblemHttpResult>> DeleteEventAsync(
        Guid id, CalendarService service, EstrichOneDbContext db, CalendarNotifications notifications, CancellationToken cancellationToken,
        [FromQuery] string? occurrence = null, [FromQuery] string? scope = null)
    {
        var editScope = Enum.TryParse<CalendarEditScope>(scope, ignoreCase: true, out var parsed) ? parsed : CalendarEditScope.Series;
        var found = await service.FindReadableAsync(id, true, cancellationToken);
        if (found is not { } f)
        {
            return NotFound("Termin nicht gefunden");
        }

        if (f.Access < CalendarAccess.Edit)
        {
            return Forbidden("Diesen Termin dürfen Sie nicht löschen.");
        }

        var removed = false;
        DateOnly? cancelledFrom = null;
        if (f.Event.IsRecurring && editScope != CalendarEditScope.Series
            && DateOnly.TryParseExact(occurrence, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            if (editScope == CalendarEditScope.Occurrence)
            {
                f.Event.Skip(day);
                cancelledFrom = day;
            }
            else if (f.Event.FirstStart() is not { } first || day <= DateOnly.FromDateTime(first))
            {
                removed = true;
            }
            else
            {
                f.Event.EndBefore(day);
                cancelledFrom = day;
            }

            f.Event.UpdatedByUserId = service.UserId;
        }
        else
        {
            removed = true;
        }

        if (removed)
        {
            db.Remove(f.Event);
        }

        notifications.Audit(removed ? "calendar.event.deleted" : "calendar.event.updated", f.Event);
        await db.SaveChangesAsync(cancellationToken);
        notifications.Publish(f.Event, f.Calendar);
        if (removed)
        {
            await notifications.CancelledAsync(f.Event, cancellationToken);
        }
        else if (cancelledFrom is { } cancelledDay)
        {
            await notifications.OccurrenceCancelledAsync(f.Event, cancelledDay, editScope == CalendarEditScope.Following, cancellationToken);
        }

        return TypedResults.NoContent();
    }

    internal static async Task<Results<Ok<CalendarEventDetail>, ProblemHttpResult>> RespondAsync(
        Guid id, RespondCalendarEventRequest request, CalendarService service, EstrichOneDbContext db, CalendarNotifications notifications,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        var found = await service.FindReadableAsync(id, false, cancellationToken);
        if (found is not { } f || !f.Event.ParticipantUserIds.Contains(service.UserId))
        {
            return NotFound("Einladung nicht gefunden");
        }

        if (!await service.InvitationsEnabledAsync(cancellationToken))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Einladungen ausgeschaltet",
                detail: "Einladungen und Zusagen sind in den Einstellungen ausgeschaltet. Eine Antwort ist nicht nötig.",
                extensions: new Dictionary<string, object?> { ["code"] = "INVITATIONS_DISABLED" });
        }

        var row = await db.Set<CalendarEventResponse>().SingleOrDefaultAsync(r => r.EventId == id && r.UserId == service.UserId, cancellationToken);
        if (row is null)
        {
            row = CalendarEventResponse.Create(id, service.UserId);
            db.Add(row);
        }

        var changed = row.Status != request.Response;
        row.Status = request.Response;
        row.Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        row.RespondedAt = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Zwei Antworten gleichzeitig (z. B. App und Web): die andere ist schon gespeichert.
            return VersionConflict(null);
        }
        if (changed)
        {
            await notifications.RespondedAsync(f.Event, f.Calendar, request.Response, cancellationToken);
        }

        return TypedResults.Ok(await DetailAsync(f.Event, f.Calendar, f.Access, db, service, cancellationToken));
    }

    private static Task StreamAsync(HttpContext http, CalendarHub hub, ICurrentUser user, TimeProvider clock) =>
        CalendarStream.RunAsync(http, hub, user.UserId, clock);

    internal static ProblemHttpResult NotFound(string title) =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: title, extensions: new Dictionary<string, object?> { ["code"] = "NOT_FOUND" });

    internal static ProblemHttpResult Forbidden(string detail) => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden,
        title: "Keine Berechtigung", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = "PERMISSION_DENIED" });

    internal static ProblemHttpResult Validation(string detail) => TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity,
        title: "Ungültige Angaben", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_FAILED" });

    internal static ProblemHttpResult InvalidRange(string detail) => TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest,
        title: "Ungültiger Zeitraum", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = "INVALID_RANGE" });

    private static ProblemHttpResult VersionConflict(long? current) => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict,
        title: "Termin wurde inzwischen geändert",
        detail: "Jemand anderes hat diesen Termin gerade geändert. Bitte neu laden und die Änderung erneut vornehmen.",
        extensions: new Dictionary<string, object?> { ["code"] = "VERSION_CONFLICT", ["currentVersion"] = current });
}
