using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Planning;

/// <param name="Url">Nur direkt nach dem Erzeugen gesetzt (danach nicht mehr abrufbar, nur widerrufbar).</param>
public sealed record CalendarFeedResponse(Guid Id, Guid? CalendarId, string? Layer, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastAccessAt,
    string? Url = null);

/// <param name="CalendarId">Kalender des Abonnements.</param>
/// <param name="Layer"><c>planning</c>: eigene Einsätze aus der Baustellenplanung (statt eines Kalenders).</param>
public sealed record CreateCalendarFeedRequest(Guid? CalendarId = null, string? Layer = null);

/// <summary>
/// Abonnierbare Kalenderadressen (iCalendar, nur lesen) für Google Kalender, Apple Kalender und Outlook. Die Adresse enthält
/// einen geheimen Schlüssel; gespeichert ist nur sein SHA-256. Der Abruf prüft bei jedem Mal die aktuellen Rechte des Benutzers.
/// </summary>
internal static class CalendarFeedEndpoints
{
    public static void Map(IEndpointRouteBuilder api, RouteGroupBuilder calendar)
    {
        calendar.MapGet("/feeds", ListAsync).WithName("ListCalendarFeeds").WithSummary("Eigene abonnierbare Kalenderadressen")
            .RequirePermission(Permissions.CalendarRead);
        calendar.MapPost("/feeds", CreateAsync).WithName("CreateCalendarFeed")
            .WithSummary("Abonnierbare Adresse (iCalendar) für einen Kalender oder die eigenen Einsätze erzeugen; die Adresse wird nur jetzt angezeigt")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarRead);
        calendar.MapDelete("/feeds/{id:guid}", RevokeAsync).WithName("RevokeCalendarFeed").WithSummary("Adresse widerrufen (Abonnements erhalten nichts mehr)")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.CalendarRead);

        api.MapGet("/public/calendar-feeds/{token}", FeedAsync).WithTags("Kalender (Abonnement)").WithName("GetCalendarFeed")
            .WithSummary("Kalender als iCalendar (text/calendar) für Abonnements; ohne Anmeldung, geheimer Schlüssel in der Adresse")
            .Produces(StatusCodes.Status200OK, contentType: "text/calendar").ProducesProblem(StatusCodes.Status404NotFound)
            .AllowAnonymous().RequireModule(AppModules.Calendar).RequireRateLimiting("auth-refresh");
    }

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Termin für iCalendar: UID bleibt stabil (übernommene UID aus dem Import, sonst ID).</summary>
    public static IcsOutputEvent ToIcs(CalendarEvent e, string? url) =>
        new(e.ICalUid is { Length: > 0 } uid && !uid.Contains('#', StringComparison.Ordinal) ? uid : $"{e.Id:N}@estrichone", e.Title, e.Description, e.Location,
            e.Start, e.End, e.AllDay,
            e.IsRecurring ? new IcsRecurrence(e.Frequency, e.Interval, e.WeekdayList, e.Until, e.Count) : null, e.ExceptionDates, e.UpdatedAt, url,
            e.ReminderMinutes, e.ExternalAttendees);

    private static async Task<Ok<List<CalendarFeedResponse>>> ListAsync(CalendarService service, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var userId = service.UserId;
        var feeds = await db.Set<CalendarFeed>().AsNoTracking().Where(f => f.UserId == userId && f.RevokedAt == null).OrderBy(f => f.CreatedAt)
            .ToListAsync(cancellationToken);
        var names = await db.Set<Calendar>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        return TypedResults.Ok(feeds.Select(f => new CalendarFeedResponse(f.Id, f.CalendarId, f.Layer,
            f.CalendarId is { } c ? names.GetValueOrDefault(c) ?? "Kalender" : "Meine Einsätze", f.CreatedAt, f.LastAccessAt)).ToList());
    }

    private static async Task<Results<Ok<CalendarFeedResponse>, ProblemHttpResult>> CreateAsync(
        CreateCalendarFeedRequest request, CalendarService service, EstrichOneDbContext db, IAuditLog audit, TimeProvider clock, HttpContext http,
        IOptions<EstrichOneOptions> options, CancellationToken cancellationToken)
    {
        string name;
        if (request.CalendarId is { } calendarId)
        {
            var calendar = await db.Set<Calendar>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == calendarId, cancellationToken);
            if (calendar is null || await service.AccessAsync(calendar, cancellationToken) == CalendarAccess.None)
            {
                return CalendarEndpoints.NotFound("Kalender nicht gefunden");
            }

            name = calendar.Name;
        }
        else if (request.Layer == CalendarFeed.PlanningLayer)
        {
            name = "Meine Einsätze";
        }
        else
        {
            return CalendarEndpoints.Validation("Bitte einen Kalender oder die eigenen Einsätze wählen.");
        }

        var userId = service.UserId;
        if (await db.Set<CalendarFeed>().CountAsync(f => f.UserId == userId && f.RevokedAt == null, cancellationToken) >= 20)
        {
            return CalendarEndpoints.Validation("Höchstens 20 Adressen. Bitte zuerst eine nicht mehr benötigte widerrufen.");
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var feed = CalendarFeed.Create(userId, request.CalendarId, request.CalendarId is null ? CalendarFeed.PlanningLayer : null, Hash(token), clock.GetUtcNow());
        db.Add(feed);
        audit.Record("calendar.feed.created", userId, "calendar_feed", feed.Id.ToString(),
            new Dictionary<string, string?> { ["calendarId"] = request.CalendarId?.ToString(), ["layer"] = feed.Layer });
        await db.SaveChangesAsync(cancellationToken);
        var url = $"{PublicAddress.Resolve(options.Value, http.Request)}/api/v1/public/calendar-feeds/{token}.ics";
        return TypedResults.Ok(new CalendarFeedResponse(feed.Id, feed.CalendarId, feed.Layer, name, feed.CreatedAt, null, url));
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

    private static async Task<IResult> FeedAsync(string token, CalendarService service, PlanningService planning, EstrichOneDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var plain = token.EndsWith(".ics", StringComparison.OrdinalIgnoreCase) ? token[..^4] : token;
        if (plain.Length is < 20 or > 100)
        {
            return CalendarEndpoints.NotFound("Kalender nicht gefunden");
        }

        var hash = Hash(plain);
        var feed = await db.Set<CalendarFeed>().SingleOrDefaultAsync(f => f.TokenHash == hash && f.RevokedAt == null, cancellationToken);
        if (feed is null || !await service.ActAsAsync(feed.UserId, cancellationToken))
        {
            return CalendarEndpoints.NotFound("Kalender nicht gefunden");
        }

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now.UtcDateTime, ICalendarFormat.Berlin));
        string ics;
        if (feed.CalendarId is { } calendarId)
        {
            var calendar = await db.Set<Calendar>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == calendarId, cancellationToken);
            if (calendar is null || await service.AccessAsync(calendar, cancellationToken) == CalendarAccess.None)
            {
                return CalendarEndpoints.NotFound("Kalender nicht gefunden");
            }

            var since = today.AddDays(-90).ToDateTime(TimeOnly.MinValue);
            var events = await db.Set<CalendarEvent>().AsNoTracking()
                .Where(e => e.CalendarId == calendarId && (e.End >= since || (e.Frequency != RecurrenceFrequency.None && (e.Until == null || e.Until >= today.AddDays(-90)))))
                .OrderBy(e => e.Start).Take(5000).ToListAsync(cancellationToken);
            ics = ICalendarFormat.Write(calendar.Name, events.Select(e => ToIcs(e, null)), now, description: calendar.Description);
        }
        else
        {
            var range = await planning.RangeAsync(today.AddDays(-30), today.AddDays(120), feed.UserId, cancellationToken);
            ics = ICalendarFormat.Write("Meine Einsätze", range.Assignments.Select(a =>
            {
                var timed = a.StartTime is not null;
                var start = a.Day.ToDateTime(a.StartTime ?? TimeOnly.MinValue);
                var end = timed ? a.Day.ToDateTime(a.EndTime is { } e && e > a.StartTime!.Value ? e : a.StartTime!.Value.AddHours(2)) : a.Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
                var details = string.Join("\n", new[] { a.Activity, a.CrewName is { } c ? $"Kolonne: {c}" : null,
                    a.People.Count > 0 ? $"Personen: {string.Join(", ", a.People.Select(p => p.Name))}" : null, a.Notes }.Where(x => !string.IsNullOrWhiteSpace(x)));
                return new IcsOutputEvent($"{a.Id:N}@einsatz.estrichone", string.Join(" ", new[] { a.BauakteNumber, a.BauakteTitle }.Where(x => !string.IsNullOrWhiteSpace(x))),
                    details, a.BauakteAddress, start, end, !timed, null, [], now);
            }), now, description: "Eigene Einsätze aus der Baustellenplanung (EstrichONE)");
        }

        feed.LastAccessAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Text(ics, "text/calendar; charset=utf-8", Encoding.UTF8);
    }
}
