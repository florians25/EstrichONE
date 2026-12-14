using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Planning;

/// <param name="RedirectUri">In der Google Cloud Console als „Autorisierte Weiterleitungs-URI“ einzutragen.</param>
/// <param name="SecretSet">Client-Secret ist hinterlegt (wird nie angezeigt).</param>
public sealed record GoogleCalendarSettingsResponse(bool Configured, bool Enabled, string? ClientId, bool SecretSet, string RedirectUri, int ConnectedUsers);

/// <param name="ClientSecret">Nur zum Ändern angeben; leer lässt das gespeicherte Secret unverändert.</param>
public sealed record SaveGoogleCalendarSettingsRequest([property: MaxLength(300)] string? ClientId, [property: MaxLength(300)] string? ClientSecret, bool Enabled);

public sealed record GoogleCalendarLinkResponse(Guid Id, string GoogleCalendarId, string Name, Guid TargetCalendarId, string? TargetCalendarName, GoogleSyncMode Mode,
    DateTimeOffset? LastSyncAt, string? LastError, int Imported, int Exported);

/// <param name="Available">Vom Administrator eingerichtet und eingeschaltet.</param>
public sealed record GoogleCalendarStatus(bool Available, bool Connected, string? Email, DateTimeOffset? ConnectedAt, DateTimeOffset? LastSyncAt, string? LastError,
    IReadOnlyList<GoogleCalendarLinkResponse> Links);

public sealed record GoogleConnectResponse(string AuthorizationUrl);

/// <param name="TargetCalendarId">Ziel in EstrichONE; leer = neuen persönlichen Kalender „Google: Name“ anlegen.</param>
public sealed record GoogleCalendarLinkRequest([property: Required, MaxLength(300)] string GoogleCalendarId, [property: MaxLength(200)] string? Name,
    Guid? TargetCalendarId, GoogleSyncMode Mode = GoogleSyncMode.Import, [property: MaxLength(7)] string? Color = null);

public sealed record SaveGoogleCalendarLinksRequest(IReadOnlyList<GoogleCalendarLinkRequest> Links);

/// <summary>
/// Google Kalender: Zugang für den Server (Verwaltung), Verbinden je Benutzer über OAuth 2.0, Auswahl der Kalender, Abgleich.
/// Ohne eingetragenen und eingeschalteten Zugang sind alle Benutzerfunktionen nicht verfügbar (409 GOOGLE_NOT_CONFIGURED).
/// </summary>
internal static class GoogleCalendarEndpoints
{
    public const string CallbackPath = "/api/v1/public/calendar/google/callback";

    public static void Map(IEndpointRouteBuilder api, RouteGroupBuilder calendar)
    {
        var google = calendar.MapGroup("/google").WithTags("Kalender: Google");
        google.MapGet("/settings", GetSettingsAsync).WithName("GetGoogleCalendarSettings").RequirePermission(Permissions.CalendarAdmin);
        google.MapPut("/settings", SaveSettingsAsync).WithName("SaveGoogleCalendarSettings")
            .WithSummary("Zugang zur Google Calendar API (OAuth-Client der Google Cloud Console) eintragen und einschalten")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarAdmin);
        google.MapGet("/status", StatusAsync).WithName("GetGoogleCalendarStatus").RequirePermission(Permissions.CalendarRead);
        google.MapPost("/connect", ConnectAsync).WithName("ConnectGoogleCalendar")
            .WithSummary("Anmeldeadresse bei Google (OAuth 2.0); nach der Zustimmung leitet Google auf den Server zurück")
            .ProducesProblem(StatusCodes.Status409Conflict).RequirePermission(Permissions.CalendarRead);
        google.MapDelete("/connection", DisconnectAsync).WithName("DisconnectGoogleCalendar")
            .WithSummary("Verbindung trennen (Zugang bei Google widerrufen); übernommene Termine bleiben").RequirePermission(Permissions.CalendarRead);
        google.MapGet("/calendars", GoogleCalendarsAsync).WithName("ListGoogleCalendars").WithSummary("Kalender im verbundenen Google-Konto")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status502BadGateway).RequirePermission(Permissions.CalendarRead);
        google.MapPut("/links", SaveLinksAsync).WithName("SaveGoogleCalendarLinks")
            .WithSummary("Abzugleichende Google-Kalender wählen: Ziel in EstrichONE und Richtung (nur übernehmen oder beidseitig)")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarRead);
        google.MapPost("/sync", SyncAsync).WithName("SyncGoogleCalendar").WithSummary("Jetzt abgleichen")
            .ProducesProblem(StatusCodes.Status409Conflict).RequirePermission(Permissions.CalendarRead);

        api.MapGet("/public/calendar/google/callback", CallbackAsync).WithTags("Kalender: Google").WithName("GoogleCalendarCallback")
            .WithSummary("Rückkehr von der Google-Anmeldung (OAuth 2.0); leitet in den Kalender weiter").AllowAnonymous().RequireModule(AppModules.Calendar)
            .RequireRateLimiting("auth-refresh");
    }

    private static string RedirectUri(IOptions<EstrichOneOptions> options, HttpRequest request) => $"{PublicAddress.Resolve(options.Value, request)}{CallbackPath}";

    private static ProblemHttpResult NotConfigured() => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Google Kalender ist nicht eingerichtet",
        detail: "Die Verbindung zu Google Kalender richtet ein Administrator unter Verwaltung › Kalender ein.",
        extensions: new Dictionary<string, object?> { ["code"] = "GOOGLE_NOT_CONFIGURED" });

    private static ProblemHttpResult NotConnected() => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Nicht verbunden",
        detail: "Bitte zuerst Google Kalender verbinden.", extensions: new Dictionary<string, object?> { ["code"] = "GOOGLE_NOT_CONNECTED" });

    private static ProblemHttpResult Upstream(string detail) => TypedResults.Problem(statusCode: StatusCodes.Status502BadGateway, title: "Google Kalender",
        detail: detail, extensions: new Dictionary<string, object?> { ["code"] = "GOOGLE_FAILED" });

    private static async Task<Ok<GoogleCalendarSettingsResponse>> GetSettingsAsync(GoogleCalendarSync sync, EstrichOneDbContext db, HttpContext http,
        IOptions<EstrichOneOptions> options, CancellationToken cancellationToken)
    {
        var settings = await sync.SettingsAsync(cancellationToken);
        return TypedResults.Ok(new GoogleCalendarSettingsResponse(settings?.Configured ?? false, settings?.Enabled ?? false, settings?.ClientId,
            settings?.ProtectedClientSecret is not null, RedirectUri(options, http.Request),
            await db.Set<GoogleCalendarConnection>().CountAsync(cancellationToken)));
    }

    private static async Task<Results<Ok<GoogleCalendarSettingsResponse>, ProblemHttpResult>> SaveSettingsAsync(SaveGoogleCalendarSettingsRequest request,
        GoogleCalendarSync sync, EstrichOneDbContext db, CalendarService service, IAuditLog audit, TimeProvider clock, HttpContext http,
        IOptions<EstrichOneOptions> options, CancellationToken cancellationToken)
    {
        var settings = await sync.SettingsAsync(cancellationToken);
        if (settings is null)
        {
            settings = new GoogleCalendarSettings();
            db.Add(settings);
        }

        var clientId = request.ClientId?.Trim();
        if (clientId is { Length: > 0 } && !clientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal))
        {
            return CalendarEndpoints.Validation("Die Client-ID endet auf „.apps.googleusercontent.com“ (Google Cloud Console › APIs und Dienste › Anmeldedaten).");
        }

        settings.ClientId = string.IsNullOrEmpty(clientId) ? null : clientId;
        if (!string.IsNullOrWhiteSpace(request.ClientSecret))
        {
            settings.ProtectedClientSecret = sync.Secrets.Protect(request.ClientSecret.Trim());
        }

        if (request.Enabled && !settings.Configured)
        {
            return CalendarEndpoints.Validation("Zum Einschalten Client-ID und Client-Secret eintragen.");
        }

        settings.Enabled = request.Enabled;
        settings.UpdatedAt = clock.GetUtcNow();
        settings.UpdatedByUserId = service.UserId;
        audit.Record("calendar.google.settings", service.UserId, "google_calendar_settings", "1",
            new Dictionary<string, string?> { ["enabled"] = request.Enabled ? "true" : "false" });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new GoogleCalendarSettingsResponse(settings.Configured, settings.Enabled, settings.ClientId, settings.ProtectedClientSecret is not null,
            RedirectUri(options, http.Request), await db.Set<GoogleCalendarConnection>().CountAsync(cancellationToken)));
    }

    private static async Task<List<GoogleCalendarLinkResponse>> LinksAsync(EstrichOneDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        var links = await db.Set<GoogleCalendarLink>().AsNoTracking().Where(l => l.UserId == userId).OrderBy(l => l.Name).ToListAsync(cancellationToken);
        var names = await db.Set<Calendar>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        return links.Select(l => new GoogleCalendarLinkResponse(l.Id, l.GoogleCalendarId, l.Name, l.TargetCalendarId, names.GetValueOrDefault(l.TargetCalendarId),
            l.Mode, l.LastSyncAt, l.LastError, l.Imported, l.Exported)).ToList();
    }

    private static async Task<Ok<GoogleCalendarStatus>> StatusAsync(GoogleCalendarSync sync, CalendarService service, EstrichOneDbContext db,
        CancellationToken cancellationToken)
    {
        var available = await sync.AvailableAsync(cancellationToken) is not null;
        var connection = await db.Set<GoogleCalendarConnection>().AsNoTracking().SingleOrDefaultAsync(c => c.UserId == service.UserId, cancellationToken);
        return TypedResults.Ok(new GoogleCalendarStatus(available, connection is not null, connection?.Email, connection?.ConnectedAt, connection?.LastSyncAt,
            connection?.LastError, connection is null ? [] : await LinksAsync(db, service.UserId, cancellationToken)));
    }

    private static async Task<Results<Ok<GoogleConnectResponse>, ProblemHttpResult>> ConnectAsync(GoogleCalendarSync sync, GoogleCalendarClient client,
        CalendarService service, HttpContext http, IOptions<EstrichOneOptions> options, CancellationToken cancellationToken)
    {
        if (await sync.AvailableAsync(cancellationToken) is not { } available)
        {
            return NotConfigured();
        }

        var redirect = RedirectUri(options, http.Request);
        var state = sync.States.Protect($"{service.UserId:N}|{redirect}", TimeSpan.FromMinutes(15));
        return TypedResults.Ok(new GoogleConnectResponse(client.AuthorizationUrl(available.Settings.ClientId!, redirect, state)));
    }

    private static async Task<IResult> CallbackAsync(GoogleCalendarSync sync, GoogleCalendarClient client, EstrichOneDbContext db, IAuditLog audit,
        TimeProvider clock, ILoggerFactory loggers, CancellationToken cancellationToken, string? code = null, string? state = null, string? error = null)
    {
        static IResult Back(string result) => Results.Redirect($"/kalender?google={result}");
        if (error is not null || string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state))
        {
            return Back("abgebrochen");
        }

        Guid userId;
        string redirect;
        try
        {
            var parts = sync.States.Unprotect(state).Split('|', 2);
            userId = Guid.ParseExact(parts[0], "N");
            redirect = parts[1];
        }
        catch (Exception exception) when (exception is System.Security.Cryptography.CryptographicException or FormatException or IndexOutOfRangeException)
        {
            return Back("abgelaufen");
        }

        if (await sync.AvailableAsync(cancellationToken) is not { } available)
        {
            return Back("nicht-eingerichtet");
        }

        try
        {
            var (access, refresh) = await client.ExchangeAsync(available.Settings.ClientId!, available.Secret, code, redirect, cancellationToken);
            var connection = await db.Set<GoogleCalendarConnection>().SingleOrDefaultAsync(c => c.UserId == userId, cancellationToken);
            if (refresh is null && connection is null)
            {
                return Back("fehler");
            }

            if (connection is null)
            {
                connection = new GoogleCalendarConnection { UserId = userId };
                db.Add(connection);
            }

            if (refresh is not null)
            {
                connection.ProtectedRefreshToken = sync.Tokens.Protect(refresh);
            }

            connection.Email = await client.EmailAsync(access, cancellationToken);
            connection.ConnectedAt = clock.GetUtcNow();
            connection.LastError = null;
            audit.Record("calendar.google.connected", userId, "google_calendar_connection", userId.ToString());
            await db.SaveChangesAsync(cancellationToken);
            return Back("verbunden");
        }
        catch (GoogleCalendarException exception)
        {
            loggers.CreateLogger("GoogleCalendar").LogWarning(exception, "Google-Anmeldung fehlgeschlagen");
            return Back("fehler");
        }
    }

    private static async Task<NoContent> DisconnectAsync(GoogleCalendarSync sync, GoogleCalendarClient client, CalendarService service, EstrichOneDbContext db,
        IAuditLog audit, CancellationToken cancellationToken)
    {
        var connection = await db.Set<GoogleCalendarConnection>().SingleOrDefaultAsync(c => c.UserId == service.UserId, cancellationToken);
        if (connection is not null)
        {
            try
            {
                await client.RevokeAsync(sync.Tokens.Unprotect(connection.ProtectedRefreshToken), cancellationToken);
            }
            catch (Exception exception) when (exception is GoogleCalendarException or System.Security.Cryptography.CryptographicException)
            {
                // Widerruf bei Google ist ein Zusatz; die Verbindung wird hier in jedem Fall entfernt.
            }

            db.Remove(connection);
            audit.Record("calendar.google.disconnected", service.UserId, "google_calendar_connection", service.UserId.ToString());
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<List<GoogleCalendarListEntry>>, ProblemHttpResult>> GoogleCalendarsAsync(GoogleCalendarSync sync, GoogleCalendarClient client,
        CalendarService service, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (await sync.AvailableAsync(cancellationToken) is null)
        {
            return NotConfigured();
        }

        var connection = await db.Set<GoogleCalendarConnection>().AsNoTracking().SingleOrDefaultAsync(c => c.UserId == service.UserId, cancellationToken);
        if (connection is null)
        {
            return NotConnected();
        }

        try
        {
            var token = await sync.AccessTokenAsync(connection, cancellationToken);
            var links = await db.Set<GoogleCalendarLink>().AsNoTracking().Where(l => l.UserId == service.UserId).ToDictionaryAsync(l => l.GoogleCalendarId, cancellationToken);
            return TypedResults.Ok((await client.CalendarsAsync(token, cancellationToken)).Select(c => new GoogleCalendarListEntry(c.Id, c.Name, c.Color, c.Primary,
                c.AccessRole is "owner" or "writer", links.GetValueOrDefault(c.Id)?.TargetCalendarId, links.GetValueOrDefault(c.Id)?.Mode))
                .OrderByDescending(c => c.Primary).ThenBy(c => c.Name, StringComparer.CurrentCulture).ToList());
        }
        catch (GoogleCalendarException exception)
        {
            return Upstream(exception.Message);
        }
    }

    private static async Task<Results<Ok<List<GoogleCalendarLinkResponse>>, ProblemHttpResult>> SaveLinksAsync(SaveGoogleCalendarLinksRequest request,
        GoogleCalendarSync sync, CalendarService service, EstrichOneDbContext db, IAuditLog audit, CancellationToken cancellationToken)
    {
        if (await sync.AvailableAsync(cancellationToken) is null)
        {
            return NotConfigured();
        }

        var userId = service.UserId;
        if (!await db.Set<GoogleCalendarConnection>().AnyAsync(c => c.UserId == userId, cancellationToken))
        {
            return NotConnected();
        }

        if (request.Links.Count > 20 || request.Links.Select(l => l.GoogleCalendarId).Distinct().Count() != request.Links.Count)
        {
            return CalendarEndpoints.Validation("Höchstens 20 verschiedene Google-Kalender.");
        }

        var existing = await db.Set<GoogleCalendarLink>().Where(l => l.UserId == userId).ToListAsync(cancellationToken);
        foreach (var gone in existing.Where(l => request.Links.All(r => r.GoogleCalendarId != l.GoogleCalendarId)))
        {
            db.Remove(gone);
        }

        foreach (var wanted in request.Links)
        {
            Guid target;
            if (wanted.TargetCalendarId is { } id)
            {
                var calendar = await db.Set<Calendar>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
                if (calendar is null || await service.AccessAsync(calendar, cancellationToken) < CalendarAccess.Edit)
                {
                    return CalendarEndpoints.Validation("In den gewählten Kalender dürfen Sie keine Termine übernehmen.");
                }

                target = id;
            }
            else
            {
                var name = $"Google: {wanted.Name ?? "Kalender"}";
                var created = Calendar.Create(Guid.CreateVersion7(), CalendarKind.Personal, userId, name.Length > 100 ? name[..100] : name,
                    (wanted.Color is { } c && System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9A-Fa-f]{6}$") ? c.ToUpperInvariant() : "#039BE5"));
                db.Add(created);
                target = created.Id;
            }

            var link = existing.SingleOrDefault(l => l.GoogleCalendarId == wanted.GoogleCalendarId);
            if (link is null)
            {
                link = new GoogleCalendarLink { Id = Guid.CreateVersion7(), UserId = userId, GoogleCalendarId = wanted.GoogleCalendarId };
                db.Add(link);
            }
            else if (link.TargetCalendarId != target)
            {
                link.SyncToken = null; // neues Ziel: vollständig neu abgleichen
            }

            link.Name = (wanted.Name ?? link.Name) is { Length: > 0 } n ? (n.Length > 200 ? n[..200] : n) : "Google Kalender";
            link.TargetCalendarId = target;
            link.Mode = wanted.Mode;
        }

        audit.Record("calendar.google.links", userId, "google_calendar_connection", userId.ToString(),
            new Dictionary<string, string?> { ["count"] = request.Links.Count.ToString(CultureInfo.InvariantCulture) });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await LinksAsync(db, userId, cancellationToken));
    }

    private static async Task<Results<Ok<List<GoogleLinkResult>>, ProblemHttpResult>> SyncAsync(GoogleCalendarSync sync, CalendarService service,
        EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (await sync.AvailableAsync(cancellationToken) is null)
        {
            return NotConfigured();
        }

        if (!await db.Set<GoogleCalendarConnection>().AnyAsync(c => c.UserId == service.UserId, cancellationToken))
        {
            return NotConnected();
        }

        return TypedResults.Ok(await sync.SyncUserAsync(service.UserId, cancellationToken));
    }
}
