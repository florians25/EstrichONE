using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Einstellungen des Kalenders (<c>EstrichOne:Calendar</c>).</summary>
public sealed class CalendarOptions
{
    public const string SectionName = "EstrichOne:Calendar";

    /// <summary>Anmeldung bei Google (OAuth 2.0). Tests zeigen auf eine Nachbildung.</summary>
    public string GoogleAuthUrl { get; set; } = "https://accounts.google.com/o/oauth2/v2/auth";
    public string GoogleTokenUrl { get; set; } = "https://oauth2.googleapis.com/token";
    public string GoogleRevokeUrl { get; set; } = "https://oauth2.googleapis.com/revoke";
    public string GoogleUserInfoUrl { get; set; } = "https://openidconnect.googleapis.com/v1/userinfo";
    public string GoogleApiBaseUrl { get; set; } = "https://www.googleapis.com/calendar/v3";

    /// <summary>Hintergrundabgleich mit Google Kalender (Tests schalten ihn ab).</summary>
    public bool GoogleWorker { get; set; } = true;
    public TimeSpan GoogleSyncInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Erinnerungen als Push (Tests schalten den Hintergrunddienst ab und stoßen Läufe selbst an).</summary>
    public bool ReminderWorker { get; set; } = true;

    /// <summary>Erster Abgleich: Termine ab so vielen Tagen in der Vergangenheit.</summary>
    public int GoogleInitialDays { get; set; } = 90;
}

public sealed class GoogleCalendarException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}

public sealed record GoogleCalendarInfo(string Id, string Name, string? Color, bool Primary, string AccessRole);

/// <summary>Seite der Termine eines Google-Kalenders (Änderungen seit dem Sync-Token oder vollständig).</summary>
public sealed record GoogleEventPage(IReadOnlyList<JsonObject> Items, string? NextPageToken, string? NextSyncToken);

/// <summary>Aufrufe an Google (OAuth und Calendar API v3) über den benannten HttpClient <see cref="HttpClientName"/>.</summary>
public sealed class GoogleCalendarClient(IHttpClientFactory factory, IOptions<CalendarOptions> options)
{
    public const string HttpClientName = "google-calendar";
    public const string Scopes = "openid email https://www.googleapis.com/auth/calendar.readonly https://www.googleapis.com/auth/calendar.events";

    private CalendarOptions Options => options.Value;

    public string AuthorizationUrl(string clientId, string redirectUri, string state) =>
        $"{Options.GoogleAuthUrl}?client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code"
        + $"&scope={Uri.EscapeDataString(Scopes)}&access_type=offline&include_granted_scopes=true&prompt=consent&state={Uri.EscapeDataString(state)}";

    private static async Task<JsonObject> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest when text.Contains("invalid_grant", StringComparison.Ordinal)
                    => "Google hat den Zugang widerrufen. Bitte Google Kalender neu verbinden.",
                HttpStatusCode.Unauthorized => "Google hat die Anmeldung abgelehnt. Bitte Google Kalender neu verbinden.",
                HttpStatusCode.Forbidden => "Google verweigert den Zugriff (Rechte oder Kontingent der Google Calendar API).",
                HttpStatusCode.Gone => "Der Abgleichstand ist abgelaufen.",
                HttpStatusCode.NotFound => "Bei Google nicht gefunden.",
                _ => $"Google antwortet mit Fehler {(int)response.StatusCode}.",
            };
            throw new GoogleCalendarException(message, response.StatusCode);
        }

        return text.Length == 0 ? [] : JsonNode.Parse(text) as JsonObject ?? [];
    }

    private async Task<JsonObject> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var http = factory.CreateClient(HttpClientName);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return await ReadAsync(response, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new GoogleCalendarException($"Google ist nicht erreichbar ({exception.Message}).");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GoogleCalendarException("Google antwortet nicht (Zeitüberschreitung).");
        }
    }

    /// <summary>Code aus der Anmeldung gegen Tokens tauschen: (Zugriffstoken, Refresh-Token).</summary>
    public async Task<(string AccessToken, string? RefreshToken)> ExchangeAsync(string clientId, string secret, string code, string redirectUri,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Options.GoogleTokenUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["code"] = code, ["client_id"] = clientId, ["client_secret"] = secret, ["redirect_uri"] = redirectUri, ["grant_type"] = "authorization_code",
            }),
        };
        var json = await SendAsync(request, cancellationToken);
        return (json["access_token"]?.GetValue<string>() ?? throw new GoogleCalendarException("Google hat kein Zugriffstoken geliefert."),
            json["refresh_token"]?.GetValue<string>());
    }

    public async Task<string> RefreshAsync(string clientId, string secret, string refreshToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Options.GoogleTokenUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["refresh_token"] = refreshToken, ["client_id"] = clientId, ["client_secret"] = secret, ["grant_type"] = "refresh_token",
            }),
        };
        var json = await SendAsync(request, cancellationToken);
        return json["access_token"]?.GetValue<string>() ?? throw new GoogleCalendarException("Google hat kein Zugriffstoken geliefert.");
    }

    public async Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Options.GoogleRevokeUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }),
        };
        await SendAsync(request, cancellationToken);
    }

    private HttpRequestMessage Api(HttpMethod method, string path, string accessToken, JsonObject? body = null)
    {
        var request = new HttpRequestMessage(method, $"{Options.GoogleApiBaseUrl}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return request;
    }

    public async Task<string?> EmailAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Options.GoogleUserInfoUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        try
        {
            return (await SendAsync(request, cancellationToken))["email"]?.GetValue<string>();
        }
        catch (GoogleCalendarException)
        {
            return null; // nur zur Anzeige
        }
    }

    public async Task<List<GoogleCalendarInfo>> CalendarsAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = Api(HttpMethod.Get, "/users/me/calendarList?maxResults=250", accessToken);
        var json = await SendAsync(request, cancellationToken);
        return (json["items"] as JsonArray ?? []).OfType<JsonObject>().Select(c => new GoogleCalendarInfo(
            c["id"]?.GetValue<string>() ?? string.Empty, c["summaryOverride"]?.GetValue<string>() ?? c["summary"]?.GetValue<string>() ?? "Kalender",
            c["backgroundColor"]?.GetValue<string>(), c["primary"]?.GetValue<bool>() ?? false, c["accessRole"]?.GetValue<string>() ?? "reader"))
            .Where(c => c.Id.Length > 0).ToList();
    }

    public async Task<GoogleEventPage> EventsAsync(string accessToken, string calendarId, string? syncToken, string? pageToken, DateTimeOffset? timeMin,
        CancellationToken cancellationToken)
    {
        var query = new StringBuilder("?maxResults=250&showDeleted=true&singleEvents=false");
        if (syncToken is not null)
        {
            query.Append("&syncToken=").Append(Uri.EscapeDataString(syncToken));
        }
        else if (timeMin is { } min)
        {
            query.Append("&timeMin=").Append(Uri.EscapeDataString(min.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)));
        }

        if (pageToken is not null)
        {
            query.Append("&pageToken=").Append(Uri.EscapeDataString(pageToken));
        }

        using var request = Api(HttpMethod.Get, $"/calendars/{Uri.EscapeDataString(calendarId)}/events{query}", accessToken);
        var json = await SendAsync(request, cancellationToken);
        return new GoogleEventPage((json["items"] as JsonArray ?? []).OfType<JsonObject>().ToList(), json["nextPageToken"]?.GetValue<string>(),
            json["nextSyncToken"]?.GetValue<string>());
    }

    public async Task<JsonObject> InsertAsync(string accessToken, string calendarId, JsonObject body, CancellationToken cancellationToken)
    {
        using var request = Api(HttpMethod.Post, $"/calendars/{Uri.EscapeDataString(calendarId)}/events", accessToken, body);
        return await SendAsync(request, cancellationToken);
    }

    public async Task<JsonObject> PatchAsync(string accessToken, string calendarId, string eventId, JsonObject body, CancellationToken cancellationToken)
    {
        using var request = Api(HttpMethod.Patch, $"/calendars/{Uri.EscapeDataString(calendarId)}/events/{Uri.EscapeDataString(eventId)}", accessToken, body);
        return await SendAsync(request, cancellationToken);
    }

    public async Task DeleteAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
    {
        using var request = Api(HttpMethod.Delete, $"/calendars/{Uri.EscapeDataString(calendarId)}/events/{Uri.EscapeDataString(eventId)}", accessToken);
        try
        {
            await SendAsync(request, cancellationToken);
        }
        catch (GoogleCalendarException exception) when (exception.Status is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            // Schon gelöscht.
        }
    }
}

/// <summary>Termine zwischen Google (JSON der Calendar API) und EstrichONE umsetzen.</summary>
public static class GoogleEventMapping
{
    private static (DateTime Value, bool AllDay)? Time(JsonNode? node)
    {
        if (node?["date"]?.GetValue<string>() is { } date && DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return (day.ToDateTime(TimeOnly.MinValue), true);
        }

        if (node?["dateTime"]?.GetValue<string>() is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
        {
            return (TimeZoneInfo.ConvertTimeFromUtc(at.UtcDateTime, ICalendarFormat.Berlin), false);
        }

        return null;
    }

    /// <summary>Google-Termin als <see cref="IcsEvent"/> (Wiederholung über die RRULE/EXDATE-Zeilen).</summary>
    public static IcsEvent? ToIcs(JsonObject item)
    {
        var start = Time(item["start"]);
        var end = Time(item["end"]);
        if (start is null)
        {
            return null;
        }

        var (begin, allDay) = start.Value;
        var finish = end?.Value ?? (allDay ? begin.AddDays(1) : begin.AddHours(1));
        if (finish <= begin)
        {
            finish = allDay ? begin.AddDays(1) : begin.AddMinutes(30);
        }

        IcsRecurrence? rule = null;
        string? warning = null;
        var exceptions = new List<DateOnly>();
        if (item["recurrence"] is JsonArray lines && lines.Count > 0)
        {
            var text = new StringBuilder("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:x\r\n");
            text.Append(allDay ? $"DTSTART;VALUE=DATE:{begin:yyyyMMdd}\r\n" : $"DTSTART;TZID=Europe/Berlin:{begin:yyyyMMdd'T'HHmmss}\r\n");
            foreach (var line in lines.Select(l => l?.GetValue<string>()).OfType<string>())
            {
                text.Append(line).Append("\r\n");
            }

            text.Append("END:VEVENT\r\nEND:VCALENDAR\r\n");
            var events = ICalendarFormat.Parse(text.ToString()).Events;
            if (events.Count > 0 && events[0] is { } parsed)
            {
                rule = parsed.Recurrence;
                warning = parsed.Warning;
                exceptions = parsed.ExceptionDates.ToList();
            }
        }

        DateOnly? recurrenceId = item["recurringEventId"] is not null && Time(item["originalStartTime"]) is { } original ? DateOnly.FromDateTime(original.Value) : null;
        var title = item["summary"]?.GetValue<string>();
        DateTimeOffset? updated = item["updated"]?.GetValue<string>() is { } u && DateTimeOffset.TryParse(u, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : null;
        var uid = item["iCalUID"]?.GetValue<string>() ?? $"{item["id"]?.GetValue<string>()}@google.com";
        return new IcsEvent(uid, string.IsNullOrWhiteSpace(title) ? "(Ohne Titel)" : title.Length > 200 ? title[..200] : title,
            item["description"]?.GetValue<string>() is { Length: > 0 } d ? (d.Length > 4000 ? d[..4000] : d) : null,
            item["location"]?.GetValue<string>() is { Length: > 0 } l ? (l.Length > 300 ? l[..300] : l) : null,
            begin, finish, allDay, rule, exceptions, recurrenceId, item["status"]?.GetValue<string>() == "cancelled", [], warning, updated);
    }

    /// <summary>EstrichONE-Termin als Google-Termin (Felder für insert bzw. patch).</summary>
    public static JsonObject ToGoogle(CalendarEvent e)
    {
        JsonObject Time(DateTime value) => e.AllDay
            ? new JsonObject { ["date"] = value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["dateTime"] = null }
            : new JsonObject { ["dateTime"] = value.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture), ["timeZone"] = "Europe/Berlin", ["date"] = null };

        var body = new JsonObject
        {
            ["summary"] = e.Title,
            ["description"] = e.Description,
            ["location"] = e.Location,
            ["start"] = Time(e.Start),
            ["end"] = Time(e.End),
        };
        var recurrence = new JsonArray();
        if (e.IsRecurring)
        {
            recurrence.Add($"RRULE:{ICalendarFormat.RuleText(new IcsRecurrence(e.Frequency, e.Interval, e.WeekdayList, e.Until, e.Count), e.AllDay, e.Start)}");
            foreach (var day in e.ExceptionDates.Order())
            {
                recurrence.Add(e.AllDay
                    ? $"EXDATE;VALUE=DATE:{day:yyyyMMdd}"
                    : $"EXDATE;TZID=Europe/Berlin:{day.ToDateTime(TimeOnly.FromDateTime(e.Start)):yyyyMMdd'T'HHmmss}");
            }
        }

        body["recurrence"] = recurrence;
        if (e.ReminderMinutes.Count > 0)
        {
            body["reminders"] = new JsonObject
            {
                ["useDefault"] = false,
                ["overrides"] = new JsonArray(e.ReminderMinutes.Take(5).Select(m => (JsonNode)new JsonObject { ["method"] = "popup", ["minutes"] = m }).ToArray()),
            };
        }

        return body;
    }
}

/// <param name="Linked">Ist mit einem EstrichONE-Kalender verknüpft.</param>
public sealed record GoogleCalendarListEntry(string Id, string Name, string? Color, bool Primary, bool Writable, Guid? LinkedCalendarId, GoogleSyncMode? Mode);

public sealed record GoogleLinkResult(Guid LinkId, string Name, int Imported, int Exported, int Deleted, string? Error);

/// <summary>Abgleich eines Benutzers mit Google Kalender (Sync-Token je Kalender, beidseitig auf Wunsch).</summary>
public sealed class GoogleCalendarSync(EstrichOneDbContext db, GoogleCalendarClient client, IDataProtectionProvider protection, CalendarHub hub,
    TimeProvider clock, IOptions<CalendarOptions> options, ISystemSettings systemSettings, ILogger<GoogleCalendarSync> logger)
{
    public const string SecretPurpose = "EstrichOne.Calendar.Google.Secret.v1";
    public const string TokenPurpose = "EstrichOne.Calendar.Google.Token.v1";
    public const string StatePurpose = "EstrichOne.Calendar.Google.State.v1";

    public IDataProtector Secrets => protection.CreateProtector(SecretPurpose);
    public IDataProtector Tokens => protection.CreateProtector(TokenPurpose);
    public ITimeLimitedDataProtector States => protection.CreateProtector(StatePurpose).ToTimeLimitedDataProtector();

    public async Task<GoogleCalendarSettings?> SettingsAsync(CancellationToken cancellationToken) =>
        await db.Set<GoogleCalendarSettings>().SingleOrDefaultAsync(s => s.Id == GoogleCalendarSettings.SingletonId, cancellationToken);

    /// <summary>Verfügbar: Modul an, Zugang eingetragen und eingeschaltet.</summary>
    public async Task<(GoogleCalendarSettings Settings, string Secret)?> AvailableAsync(CancellationToken cancellationToken)
    {
        if (!(await systemSettings.GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Calendar))
        {
            return null;
        }

        var settings = await SettingsAsync(cancellationToken);
        if (settings is not { Enabled: true, Configured: true })
        {
            return null;
        }

        try
        {
            return (settings, Secrets.Unprotect(settings.ProtectedClientSecret!));
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null; // Schlüsselring fehlt (Wiederherstellung ohne .keys): Zugang neu eintragen.
        }
    }

    public async Task<string> AccessTokenAsync(GoogleCalendarConnection connection, CancellationToken cancellationToken)
    {
        var available = await AvailableAsync(cancellationToken) ?? throw new GoogleCalendarException("Google Kalender ist nicht eingerichtet.");
        string refresh;
        try
        {
            refresh = Tokens.Unprotect(connection.ProtectedRefreshToken);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            throw new GoogleCalendarException("Die Verbindung ist nicht mehr lesbar. Bitte Google Kalender neu verbinden.");
        }

        return await client.RefreshAsync(available.Settings.ClientId!, available.Secret, refresh, cancellationToken);
    }

    /// <summary>Alle verknüpften Kalender eines Benutzers abgleichen.</summary>
    public async Task<List<GoogleLinkResult>> SyncUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var connection = await db.Set<GoogleCalendarConnection>().SingleOrDefaultAsync(c => c.UserId == userId, cancellationToken);
        if (connection is null)
        {
            return [];
        }

        var results = new List<GoogleLinkResult>();
        string token;
        try
        {
            token = await AccessTokenAsync(connection, cancellationToken);
        }
        catch (GoogleCalendarException exception)
        {
            connection.LastError = exception.Message;
            await db.SaveChangesAsync(cancellationToken);
            return [new GoogleLinkResult(Guid.Empty, "Google Kalender", 0, 0, 0, exception.Message)];
        }

        var links = await db.Set<GoogleCalendarLink>().Where(l => l.UserId == userId).OrderBy(l => l.Name).ToListAsync(cancellationToken);
        foreach (var link in links)
        {
            results.Add(await SyncLinkAsync(link, token, cancellationToken));
        }

        connection.LastSyncAt = clock.GetUtcNow();
        connection.LastError = results.FirstOrDefault(r => r.Error is not null)?.Error;
        await db.SaveChangesAsync(cancellationToken);
        return results;
    }

    private static long NextVersion(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<CalendarEvent> entry) =>
        entry.State == EntityState.Added ? 1 : (long)entry.Property(nameof(CalendarEvent.Version)).OriginalValue! + 1;

    private async Task<GoogleLinkResult> SyncLinkAsync(GoogleCalendarLink link, string token, CancellationToken cancellationToken)
    {
        int imported = 0, exported = 0, deleted = 0;
        try
        {
            // 1. Änderungen aus Google holen (mit Sync-Token nur Änderungen; 410 = Stand abgelaufen, vollständig neu).
            var items = new List<JsonObject>();
            string? next = null;
            string? syncToken = link.SyncToken;
            for (var page = 0; page < 200; page++)
            {
                GoogleEventPage result;
                try
                {
                    result = await client.EventsAsync(token, link.GoogleCalendarId, syncToken, next,
                        syncToken is null ? clock.GetUtcNow().AddDays(-options.Value.GoogleInitialDays) : null, cancellationToken);
                }
                catch (GoogleCalendarException exception) when (exception.Status == HttpStatusCode.Gone && syncToken is not null)
                {
                    syncToken = null;
                    next = null;
                    items.Clear();
                    continue;
                }

                items.AddRange(result.Items);
                next = result.NextPageToken;
                if (next is null)
                {
                    link.SyncToken = result.NextSyncToken ?? link.SyncToken;
                    break;
                }
            }

            // Abgesagte Termine: in inkrementellen Antworten nur mit ID; über die gespeicherte Google-ID zuordnen.
            foreach (var cancelled in items.Where(i => i["status"]?.GetValue<string>() == "cancelled"))
            {
                var id = cancelled["id"]?.GetValue<string>();
                if (cancelled["recurringEventId"]?.GetValue<string>() is { } seriesId
                    && GoogleEventMapping.ToIcs(cancelled) is { RecurrenceId: { } day }
                    && await db.Set<CalendarEvent>().SingleOrDefaultAsync(e => e.CalendarId == link.TargetCalendarId && e.GoogleEventId == seriesId, cancellationToken) is { } master)
                {
                    master.Skip(day);
                    master.GoogleSyncedVersion = NextVersion(db.Entry(master));
                    deleted++;
                }

                if (id is not null && await db.Set<CalendarEvent>().SingleOrDefaultAsync(e => e.CalendarId == link.TargetCalendarId && e.GoogleEventId == id, cancellationToken) is { } gone)
                {
                    db.Remove(gone);
                    deleted++;
                }
            }

            var active = items.Where(i => i["status"]?.GetValue<string>() != "cancelled").ToList();
            var mapped = active.Select(i => (Item: i, Ics: GoogleEventMapping.ToIcs(i))).Where(x => x.Ics is not null).ToList();
            var twoWay = link.Mode == GoogleSyncMode.TwoWay;
            var (created, updated, _, _, _, changed) = await CalendarImporter.ApplyAsync(db, link.TargetCalendarId, link.UserId,
                mapped.Select(x => x.Ics!).ToList(), null, true, cancellationToken,
                keepLocal: (e, local) => twoWay && local.GoogleSyncedVersion != local.Version && local.UpdatedAt > (e.LastModified ?? DateTimeOffset.MinValue));
            imported += created + updated;

            // Google-ID und ETag an den Terminen merken (auch an unveränderten, z. B. nach einem vorherigen Dateiimport).
            var byKey = mapped.ToDictionary(x => CalendarImporter.Key(x.Ics!), x => x.Item);
            var keys = byKey.Keys.ToList();
            var tracked = await db.Set<CalendarEvent>().Where(e => e.CalendarId == link.TargetCalendarId && e.ICalUid != null && keys.Contains(e.ICalUid))
                .ToListAsync(cancellationToken);
            foreach (var e in tracked.Concat(changed).Distinct())
            {
                if (e.ICalUid is { } key && byKey.TryGetValue(key, out var item))
                {
                    var entry = db.Entry(e);
                    var touched = entry.State is EntityState.Added or EntityState.Modified;
                    if (e.GoogleEventId != item["id"]?.GetValue<string>() || e.GoogleEtag != item["etag"]?.GetValue<string>() || touched)
                    {
                        e.GoogleEventId = item["id"]?.GetValue<string>();
                        e.GoogleEtag = item["etag"]?.GetValue<string>();
                        if (touched || e.GoogleSyncedVersion is null || e.GoogleSyncedVersion == e.Version)
                        {
                            e.GoogleSyncedVersion = NextVersion(entry);
                        }
                    }
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            // 2. Beidseitig: Löschungen und lokale Änderungen nach Google schreiben.
            if (twoWay)
            {
                var deletions = await db.Set<GoogleCalendarDeletion>().Where(d => d.LinkId == link.Id).ToListAsync(cancellationToken);
                foreach (var deletion in deletions)
                {
                    await client.DeleteAsync(token, link.GoogleCalendarId, deletion.GoogleEventId, cancellationToken);
                    db.Remove(deletion);
                    exported++;
                }

                var local = await db.Set<CalendarEvent>().Where(e => e.CalendarId == link.TargetCalendarId
                        && (e.GoogleEventId == null || e.GoogleSyncedVersion == null || e.GoogleSyncedVersion != e.Version))
                    .OrderBy(e => e.Start).Take(500).ToListAsync(cancellationToken);
                foreach (var e in local)
                {
                    JsonObject saved;
                    if (e.GoogleEventId is { } googleId)
                    {
                        try
                        {
                            saved = await client.PatchAsync(token, link.GoogleCalendarId, googleId, GoogleEventMapping.ToGoogle(e), cancellationToken);
                        }
                        catch (GoogleCalendarException exception) when (exception.Status is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                        {
                            saved = await client.InsertAsync(token, link.GoogleCalendarId, GoogleEventMapping.ToGoogle(e), cancellationToken);
                        }
                    }
                    else
                    {
                        saved = await client.InsertAsync(token, link.GoogleCalendarId, GoogleEventMapping.ToGoogle(e), cancellationToken);
                    }

                    e.GoogleEventId = saved["id"]?.GetValue<string>();
                    e.GoogleEtag = saved["etag"]?.GetValue<string>();
                    e.ICalUid ??= saved["iCalUID"]?.GetValue<string>();
                    e.GoogleSyncedVersion = NextVersion(db.Entry(e));
                    exported++;
                }

                await db.SaveChangesAsync(cancellationToken);
            }

            link.LastSyncAt = clock.GetUtcNow();
            link.LastError = null;
            link.Imported += imported + deleted;
            link.Exported += exported;
            await db.SaveChangesAsync(cancellationToken);
            if (imported + deleted + exported > 0)
            {
                hub.Publish(new CalendarChange("calendar", link.TargetCalendarId));
            }

            return new GoogleLinkResult(link.Id, link.Name, imported, exported, deleted, null);
        }
        catch (Exception exception) when (exception is GoogleCalendarException or DbUpdateException)
        {
            logger.LogWarning(exception, "Abgleich mit Google Kalender {Link} fehlgeschlagen", link.Id);
            db.ChangeTracker.Clear();
            var fresh = await db.Set<GoogleCalendarLink>().SingleOrDefaultAsync(l => l.Id == link.Id, cancellationToken);
            var message = exception is GoogleCalendarException ? exception.Message : "Speichern fehlgeschlagen.";
            if (fresh is not null)
            {
                fresh.LastError = message;
                fresh.LastSyncAt = clock.GetUtcNow();
                await db.SaveChangesAsync(cancellationToken);
            }

            return new GoogleLinkResult(link.Id, link.Name, imported, exported, deleted, message);
        }
    }
}

/// <summary>Gleicht alle verbundenen Benutzer regelmäßig mit Google Kalender ab (nur wenn eingerichtet und eingeschaltet).</summary>
internal sealed class GoogleCalendarWorker(IServiceScopeFactory scopes, IOptions<CalendarOptions> options, TimeProvider clock, ILogger<GoogleCalendarWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.GoogleWorker)
        {
            return;
        }

        await Task.Delay(TimeSpan.FromMinutes(2), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(scopes, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Abgleich mit Google Kalender fehlgeschlagen");
            }

            await Task.Delay(options.Value.GoogleSyncInterval, clock, stoppingToken);
        }
    }

    public static async Task RunOnceAsync(IServiceScopeFactory scopes, CancellationToken cancellationToken)
    {
        List<Guid> users;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var sync = scope.ServiceProvider.GetRequiredService<GoogleCalendarSync>();
            if (await sync.AvailableAsync(cancellationToken) is null)
            {
                return;
            }

            users = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<GoogleCalendarConnection>().AsNoTracking()
                .Select(c => c.UserId).ToListAsync(cancellationToken);
        }

        foreach (var user in users)
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<GoogleCalendarSync>().SyncUserAsync(user, cancellationToken);
        }
    }
}
