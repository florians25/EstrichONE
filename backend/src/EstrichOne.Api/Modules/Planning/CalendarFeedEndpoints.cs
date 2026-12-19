using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace EstrichOne.Api.Modules.Planning;

/// <param name="Name">Bezeichnung: eigene Angabe oder die Namen der Kalender.</param>
/// <param name="CalendarIds">Kalender des Abonnements.</param>
/// <param name="IncludePlanning">Eigene Einsätze aus der Baustellenplanung.</param>
/// <param name="Url">Nur direkt nach dem Erzeugen bzw. Neuerzeugen gesetzt (danach nicht mehr abrufbar, nur neu erzeugbar oder widerrufbar).</param>
/// <param name="WebcalUrl">Dieselbe Adresse mit <c>webcal://</c>: öffnet auf vielen Geräten direkt das Abonnieren in der Kalender-App.</param>
/// <param name="CalendarId">Veraltet: erster Kalender (für ältere Apps).</param>
/// <param name="Layer">Veraltet: <c>planning</c>, wenn nur die eigenen Einsätze enthalten sind.</param>
public sealed record CalendarFeedResponse(Guid Id, Guid? CalendarId, string? Layer, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastAccessAt,
    string? Url = null, IReadOnlyList<Guid>? CalendarIds = null, bool IncludePlanning = false, string? WebcalUrl = null, string? Label = null,
    IReadOnlyList<string>? CalendarNames = null);

/// <param name="CalendarIds">Ein oder mehrere sichtbare Kalender.</param>
/// <param name="IncludePlanning">Eigene Einsätze aus der Baustellenplanung einschließen.</param>
/// <param name="Name">Eigene Bezeichnung, z. B. „Handy“ (optional).</param>
/// <param name="CalendarId">Veraltet: ein Kalender (gleichbedeutend mit <c>CalendarIds = [CalendarId]</c>).</param>
/// <param name="Layer">Veraltet: <c>planning</c> für die eigenen Einsätze.</param>
public sealed record CreateCalendarFeedRequest(Guid? CalendarId = null, string? Layer = null, IReadOnlyList<Guid>? CalendarIds = null,
    bool IncludePlanning = false, [property: MaxLength(100)] string? Name = null);

/// <summary>
/// Abonnierbare Kalenderadressen (iCalendar, nur lesen) für Kalender-Apps wie Outlook, Apple Kalender oder Android. Die
/// Adresse enthält einen geheimen Schlüssel mit 256 Bit; gespeichert ist nur sein SHA-256. Der Abruf prüft bei jedem Mal die
/// aktuellen Rechte des Benutzers wie in der Kalenderansicht: private Kalender anderer Benutzer und Kalender ohne Zugriff
/// erscheinen nie. Unbekannte, widerrufene und ungültige Adressen erhalten dieselbe Antwort (404 ohne Einzelheiten).
/// </summary>
internal static class CalendarFeedEndpoints
{
    public const int MaxFeedsPerUser = 20;
    public const int MaxEvents = 5000;

    public static void Map(IEndpointRouteBuilder api, RouteGroupBuilder calendar)
    {
        calendar.MapGet("/feeds", ListAsync).WithName("ListCalendarFeeds").WithSummary("Eigene abonnierbare Kalenderadressen")
            .RequirePermission(Permissions.CalendarRead);
        calendar.MapPost("/feeds", CreateAsync).WithName("CreateCalendarFeed")
            .WithSummary("Abonnierbare Adresse (iCalendar) für einen oder mehrere Kalender und die eigenen Einsätze erzeugen; die Adresse wird nur jetzt angezeigt")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarRead);
        calendar.MapPost("/feeds/{id:guid}/rotate", RotateAsync).WithName("RotateCalendarFeed")
            .WithSummary("Neue Adresse erzeugen: die bisherige gilt ab sofort nicht mehr, Abonnements müssen neu eingerichtet werden")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.CalendarRead);
        calendar.MapDelete("/feeds/{id:guid}", RevokeAsync).WithName("RevokeCalendarFeed").WithSummary("Adresse widerrufen (Abonnements erhalten nichts mehr)")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.CalendarRead);

        api.MapGet("/public/calendar-feeds/{token}", FeedAsync).WithTags("Kalender (Abonnement)").WithName("GetCalendarFeed")
            .WithSummary("Kalender als iCalendar (text/calendar) für Abonnements; ohne Anmeldung, geheimer Schlüssel in der Adresse")
            .Produces(StatusCodes.Status200OK, contentType: "text/calendar").Produces(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .AllowAnonymous().RequireModule(AppModules.Calendar).RequireRateLimiting(PlanningModule.FeedRateLimitPolicy);
    }

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Neuer Schlüssel: 32 Byte (256 Bit) aus dem Zufallsgenerator, Base64url ohne Auffüllung (43 Zeichen).</summary>
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// Termin für iCalendar: UID bleibt stabil (übernommene UID aus dem Import, sonst ID). Bei Serien steht als DTSTART das erste
    /// echte Vorkommen: nach RFC 5545 zählt DTSTART immer als Termin, auch wenn sein Wochentag nicht in BYDAY steht (sonst zeigten
    /// abonnierende Kalender einen zusätzlichen Termin am ersten Tag).
    /// </summary>
    public static IcsOutputEvent ToIcs(CalendarEvent e, string? url)
    {
        var start = e.FirstStart() ?? e.Start;
        return new(e.ICalUid is { Length: > 0 } uid && !uid.Contains('#', StringComparison.Ordinal) ? uid : $"{e.Id:N}@estrichone", e.Title, e.Description, e.Location,
            start, start + e.Duration, e.AllDay,
            e.IsRecurring ? new IcsRecurrence(e.Frequency, e.Interval, e.WeekdayList, e.Until, e.Count) : null, e.ExceptionDates, e.UpdatedAt, url,
            e.ReminderMinutes, e.ExternalAttendees);
    }

    private static string Address(IOptions<EstrichOneOptions> options, HttpRequest request, string token) =>
        $"{PublicAddress.Resolve(options.Value, request)}/api/v1/public/calendar-feeds/{token}.ics";

    private static string Webcal(string url) => url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? "webcal://" + url[8..]
        : url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "webcal://" + url[7..] : url;

    private static CalendarFeedResponse Response(CalendarFeed f, IReadOnlyDictionary<Guid, string> names, string? url = null)
    {
        var calendarIds = f.AllCalendarIds;
        var calendarNames = calendarIds.Select(id => names.GetValueOrDefault(id)).OfType<string>().ToList();
        var parts = calendarNames.Concat(f.Planning ? ["Meine Einsätze"] : []).ToList();
        var name = f.Name ?? (parts.Count == 0 ? "Kalender" : string.Join(", ", parts));
        return new CalendarFeedResponse(f.Id, calendarIds.Count > 0 ? calendarIds[0] : null, calendarIds.Count == 0 && f.Planning ? CalendarFeed.PlanningLayer : null,
            name, f.CreatedAt, f.LastAccessAt, url, calendarIds, f.Planning, url is null ? null : Webcal(url), f.Name, calendarNames);
    }

    private static async Task<Ok<List<CalendarFeedResponse>>> ListAsync(CalendarService service, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var userId = service.UserId;
        var feeds = await db.Set<CalendarFeed>().AsNoTracking().Where(f => f.UserId == userId && f.RevokedAt == null).OrderBy(f => f.CreatedAt)
            .ToListAsync(cancellationToken);
        var names = (await service.VisibleCalendarsAsync(false, cancellationToken)).ToDictionary(c => c.Calendar.Id, c => c.Calendar.Name);
        return TypedResults.Ok(feeds.Select(f => Response(f, names)).ToList());
    }

    private static async Task<Results<Ok<CalendarFeedResponse>, ProblemHttpResult>> CreateAsync(
        CreateCalendarFeedRequest request, CalendarService service, EstrichOneDbContext db, IAuditLog audit, TimeProvider clock, HttpContext http,
        IOptions<EstrichOneOptions> options, CancellationToken cancellationToken)
    {
        var calendarIds = (request.CalendarIds ?? []).Concat(request.CalendarId is { } single ? [single] : []).Distinct().ToList();
        var planning = request.IncludePlanning || request.Layer == CalendarFeed.PlanningLayer;
        if (calendarIds.Count == 0 && !planning)
        {
            return CalendarEndpoints.Validation("Bitte mindestens einen Kalender oder die eigenen Einsätze wählen.");
        }

        if (calendarIds.Count > 50)
        {
            return CalendarEndpoints.Validation("Höchstens 50 Kalender je Adresse.");
        }

        var visible = (await service.VisibleCalendarsAsync(false, cancellationToken)).ToDictionary(c => c.Calendar.Id, c => c.Calendar.Name);
        if (calendarIds.Any(id => !visible.ContainsKey(id)))
        {
            return CalendarEndpoints.NotFound("Kalender nicht gefunden");
        }

        var userId = service.UserId;
        if (await db.Set<CalendarFeed>().CountAsync(f => f.UserId == userId && f.RevokedAt == null, cancellationToken) >= MaxFeedsPerUser)
        {
            return CalendarEndpoints.Validation($"Höchstens {MaxFeedsPerUser} Adressen. Bitte zuerst eine nicht mehr benötigte widerrufen.");
        }

        var token = NewToken();
        var feed = CalendarFeed.Create(userId, calendarIds, planning, request.Name, Hash(token), clock.GetUtcNow());
        db.Add(feed);
        audit.Record("calendar.feed.created", userId, "calendar_feed", feed.Id.ToString(), new Dictionary<string, string?>
        {
            ["calendars"] = string.Join(",", calendarIds),
            ["planning"] = planning ? "true" : "false",
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(Response(feed, visible, Address(options, http.Request, token)));
    }

    private static async Task<Results<Ok<CalendarFeedResponse>, ProblemHttpResult>> RotateAsync(Guid id, CalendarService service, EstrichOneDbContext db,
        IAuditLog audit, HttpContext http, IOptions<EstrichOneOptions> options, CancellationToken cancellationToken)
    {
        var userId = service.UserId;
        var feed = await db.Set<CalendarFeed>().SingleOrDefaultAsync(f => f.Id == id && f.UserId == userId && f.RevokedAt == null, cancellationToken);
        if (feed is null)
        {
            return CalendarEndpoints.NotFound("Adresse nicht gefunden");
        }

        var token = NewToken();
        feed.Rotate(Hash(token));
        audit.Record("calendar.feed.rotated", userId, "calendar_feed", feed.Id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        var names = (await service.VisibleCalendarsAsync(false, cancellationToken)).ToDictionary(c => c.Calendar.Id, c => c.Calendar.Name);
        return TypedResults.Ok(Response(feed, names, Address(options, http.Request, token)));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RevokeAsync(Guid id, CalendarService service, EstrichOneDbContext db, IAuditLog audit,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        var userId = service.UserId;
        var feed = await db.Set<CalendarFeed>().SingleOrDefaultAsync(f => f.Id == id && f.UserId == userId && f.RevokedAt == null, cancellationToken);
        if (feed is null)
        {
            return CalendarEndpoints.NotFound("Adresse nicht gefunden");
        }

        feed.RevokedAt = clock.GetUtcNow();
        audit.Record("calendar.feed.revoked", userId, "calendar_feed", feed.Id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Einheitliche Antwort für unbekannte, widerrufene, ungültige oder nicht mehr berechtigte Adressen.</summary>
    private static IResult Unknown(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.NotFound();
    }

    /// <summary>Zeitraum des Abonnements: Beginn (einschließlich) und Ende (ausschließlich), Ortszeit Berlin.</summary>
    public static (DateOnly From, DateOnly To) Window(DateTimeOffset now, CalendarOptions options)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now.UtcDateTime, ICalendarFormat.Berlin));
        return (today.AddMonths(-Math.Clamp(options.FeedMonthsBack, 0, 24)), today.AddMonths(Math.Clamp(options.FeedMonthsAhead, 1, 36)));
    }

    private static async Task<IResult> FeedAsync(string token, HttpContext http, CalendarService service, EstrichOneDbContext db, TimeProvider clock,
        IOptions<CalendarOptions> calendarOptions, ISystemSettings systemSettings, CancellationToken cancellationToken)
    {
        var plain = token.EndsWith(".ics", StringComparison.OrdinalIgnoreCase) ? token[..^4] : token;
        if (plain.Length is < 20 or > 100 || !plain.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return Unknown(http);
        }

        var hash = Hash(plain);
        var feed = await db.Set<CalendarFeed>().SingleOrDefaultAsync(f => f.TokenHash == hash && f.RevokedAt == null, cancellationToken);
        if (feed is null || !await service.ActAsAsync(feed.UserId, cancellationToken))
        {
            return Unknown(http);
        }

        // Rechte wie in der Kalenderansicht, bei jedem Abruf neu: private Kalender anderer und Kalender ohne Zugriff fallen weg.
        var wanted = feed.AllCalendarIds;
        var calendars = new List<Calendar>();
        var access = new Dictionary<Guid, CalendarAccess>();
        foreach (var calendar in await db.Set<Calendar>().AsNoTracking().Where(c => wanted.Contains(c.Id) && c.IsActive).ToListAsync(cancellationToken))
        {
            var level = await service.AccessAsync(calendar, cancellationToken);
            if (level > CalendarAccess.None)
            {
                calendars.Add(calendar);
                access[calendar.Id] = level;
            }
        }

        var planningAllowed = feed.Planning && (await service.RightsAsync(cancellationToken)).PlanningRead;
        if (calendars.Count == 0 && !planningAllowed)
        {
            return Unknown(http);
        }

        var now = clock.GetUtcNow();
        var (from, to) = Window(now, calendarOptions.Value);
        var since = from.ToDateTime(TimeOnly.MinValue);
        var until = to.ToDateTime(TimeOnly.MinValue);
        var calendarIds = calendars.Select(c => c.Id).ToList();
        var events = calendarIds.Count == 0 ? [] : await db.Set<CalendarEvent>().AsNoTracking()
            .Where(e => calendarIds.Contains(e.CalendarId) && e.Start < until
                && (e.End >= since || (e.Frequency != RecurrenceFrequency.None && (e.Until == null || e.Until >= from))))
            .OrderBy(e => e.Start).Take(MaxEvents).ToListAsync(cancellationToken);

        // Dieselbe UID darf in einem Abonnement nur einmal vorkommen (z. B. dieselbe Datei in zwei Kalender importiert).
        var uids = new HashSet<string>(StringComparer.Ordinal);
        var output = new List<IcsOutputEvent>(events.Count);
        foreach (var e in events)
        {
            if (e.FirstStart() is null)
            {
                continue; // Serie ohne Vorkommen (Ende vor dem Beginn): nichts ausgeben.
            }

            var item = ToIcs(e, null);
            if (CalendarEndpoints.IsMasked(e, access[e.CalendarId], feed.UserId))
            {
                // Privater Termin anderer: nur „Beschäftigt“ ohne Ort, Beschreibung, Teilnehmer oder Erinnerungen.
                item = item with { Title = CalendarEndpoints.PrivateTitle, Description = null, Location = null, ReminderMinutes = [], Attendees = [] };
            }

            output.Add(uids.Add(item.Uid) ? item : item with { Uid = $"{e.Id:N}@estrichone" });
        }

        if (planningAllowed)
        {
            var inspections = (await systemSettings.GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Inspections);
            output.AddRange(await AssignmentsAsync(db, feed.UserId, from, to, now, inspections, cancellationToken));
        }

        var parts = calendars.Select(c => c.Name).Concat(planningAllowed ? ["Meine Einsätze"] : []).ToList();
        var title = feed.Name ?? string.Join(", ", parts);
        var description = calendars.Count == 1 && !planningAllowed ? calendars[0].Description : "Abonnement aus EstrichONE (nur lesen)";
        var ics = ICalendarFormat.Write(title, output, now, description: description);

        feed.LastAccessAt = now;
        await db.SaveChangesAsync(cancellationToken);

        // Zwischenspeicher: Inhalt ändert sich mit den Terminen; ETag ohne Zeitstempel, damit unveränderte Kalender 304 erhalten.
        var etag = $"\"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(StampFree(ics))))[..32]}\"";
        var headers = http.Response.Headers;
        headers.CacheControl = "private, max-age=900";
        headers.ETag = etag;
        headers["X-Robots-Tag"] = "noindex, nofollow";
        headers["Referrer-Policy"] = "no-referrer";
        headers.ContentDisposition = "inline; filename=\"kalender.ics\"";
        if (http.Request.Headers.IfNoneMatch.Any(v => v is not null && v.Split(',').Any(t => t.Trim() == etag || t.Trim() == "W/" + etag)))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        return Results.Text(ics, "text/calendar; charset=utf-8", Encoding.UTF8);
    }

    /// <summary>Inhalt ohne DTSTAMP (ändert sich bei jedem Abruf) für den ETag.</summary>
    private static string StampFree(string ics) =>
        string.Join("\r\n", ics.Split("\r\n").Where(l => !l.StartsWith("DTSTAMP:", StringComparison.Ordinal)));

    /// <summary>Eigene Einsätze aus der Baustellenplanung im Zeitraum (nur Einsätze, in denen der Benutzer eingeteilt ist).</summary>
    private static async Task<List<IcsOutputEvent>> AssignmentsAsync(EstrichOneDbContext db, Guid userId, DateOnly from, DateOnly to, DateTimeOffset now,
        bool inspections, CancellationToken cancellationToken)
    {
        var assignments = await db.Set<Assignment>().AsNoTracking()
            .Where(a => a.Day >= from && a.Day < to && a.UserIds.Contains(userId) && (inspections || a.Kind != AssignmentKind.InitialInspection))
            .OrderBy(a => a.Day).ThenBy(a => a.StartTime).Take(MaxEvents).ToListAsync(cancellationToken);
        var bauakteIds = assignments.Select(a => a.BauakteId).Distinct().ToList();
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => bauakteIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);
        var crewIds = assignments.Where(a => a.CrewId != null).Select(a => a.CrewId!.Value).Distinct().ToList();
        var crews = await db.Set<Crew>().AsNoTracking().Where(c => crewIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var userIds = assignments.SelectMany(a => a.UserIds).Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        return assignments.Select(a =>
        {
            var bauakte = bauakten.GetValueOrDefault(a.BauakteId);
            var place = bauakte is null ? null : string.Join(" ", new[] { bauakte.PostalCode, bauakte.City }.Where(s => !string.IsNullOrEmpty(s)));
            var address = bauakte is null ? null : string.Join(", ", new[] { bauakte.Street, place }.Where(s => !string.IsNullOrEmpty(s)));
            var timed = a.StartTime is not null;
            var start = a.Day.ToDateTime(a.StartTime ?? TimeOnly.MinValue);
            var end = timed
                ? a.Day.ToDateTime(a.EndTime is { } e && e > a.StartTime!.Value ? e : a.StartTime!.Value.AddHours(2))
                : a.Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var people = a.UserIds.Select(id => users.GetValueOrDefault(id)).OfType<string>().Order(StringComparer.CurrentCulture).ToList();
            var details = string.Join("\n", new[]
            {
                a.Activity, a.CrewId is { } c && crews.TryGetValue(c, out var crew) ? $"Kolonne: {crew}" : null,
                people.Count > 0 ? $"Personen: {string.Join(", ", people)}" : null, a.Notes,
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var title = string.Join(" ", new[] { bauakte?.Number, bauakte?.Title ?? "Einsatz" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            return new IcsOutputEvent($"{a.Id:N}@einsatz.estrichone", title, details, string.IsNullOrEmpty(address) ? null : address, start, end, !timed, null, [],
                a.UpdatedAt == default ? now : a.UpdatedAt);
        }).ToList();
    }
}
