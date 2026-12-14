using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Nachbildung von Google (OAuth-Token, Benutzerinfo, Calendar API v3): Kalenderliste, Termine mit Sync-Token,
/// Anlegen, Ändern, Löschen. Es geht keine Anfrage ins Internet.
/// </summary>
internal sealed class FakeGoogle : HttpMessageHandler
{
    public List<(HttpMethod Method, string Url, string? Body)> Requests { get; } = [];

    /// <summary>Termine je Google-Kalender.</summary>
    public Dictionary<string, List<JsonObject>> Events { get; } = new() { ["demo@example.com"] = [], ["feiertage"] = [] };

    /// <summary>Änderungen seit dem letzten Sync-Token (inkrementelle Antwort).</summary>
    public List<JsonObject> Changes { get; } = [];

    private int _sequence;

    private static HttpResponseMessage Json(JsonNode body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var url = request.RequestUri!;
        lock (Requests)
        {
            Requests.Add((request.Method, url.ToString(), body));
        }

        if (url.AbsolutePath == "/token")
        {
            return body!.Contains("code=falsch", StringComparison.Ordinal)
                ? Json(new JsonObject { ["error"] = "invalid_grant" }, HttpStatusCode.BadRequest)
                : Json(new JsonObject { ["access_token"] = "zugang-1", ["refresh_token"] = "erneuern-1", ["expires_in"] = 3600 });
        }

        if (url.AbsolutePath == "/revoke")
        {
            return Json(new JsonObject());
        }

        if (url.AbsolutePath == "/v1/userinfo")
        {
            return Json(new JsonObject { ["email"] = "demo@example.com" });
        }

        if (request.Headers.Authorization?.Parameter != "zugang-1")
        {
            return Json(new JsonObject { ["error"] = new JsonObject { ["message"] = "Invalid Credentials" } }, HttpStatusCode.Unauthorized);
        }

        var path = Uri.UnescapeDataString(url.AbsolutePath);
        if (path.EndsWith("/users/me/calendarList", StringComparison.Ordinal))
        {
            return Json(new JsonObject
            {
                ["items"] = new JsonArray(
                    new JsonObject { ["id"] = "demo@example.com", ["summary"] = "Demo", ["primary"] = true, ["accessRole"] = "owner", ["backgroundColor"] = "#0b8043" },
                    new JsonObject { ["id"] = "feiertage", ["summary"] = "Feiertage in Deutschland", ["accessRole"] = "reader" }),
            });
        }

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries); // calendar, v3, calendars, {id}, events, [{eventId}]
        var calendar = parts[3];
        var events = Events[calendar];
        if (parts.Length == 5 && request.Method == HttpMethod.Get)
        {
            var incremental = url.Query.Contains("syncToken=", StringComparison.Ordinal);
            var items = incremental ? Changes.ToList() : events.Where(e => e["status"]?.GetValue<string>() != "cancelled").ToList();
            if (incremental)
            {
                Changes.Clear();
            }

            return Json(new JsonObject
            {
                ["items"] = new JsonArray(items.Select(i => (JsonNode)i.DeepClone()).ToArray()),
                ["nextSyncToken"] = $"sync-{++_sequence}",
            });
        }

        if (parts.Length == 5 && request.Method == HttpMethod.Post)
        {
            var created = JsonNode.Parse(body!)!.AsObject();
            var id = $"g{++_sequence}";
            created["id"] = id;
            created["iCalUID"] = $"{id}@google.com";
            created["etag"] = $"\"e{_sequence}\"";
            created["status"] = "confirmed";
            events.Add(created);
            return Json(created.DeepClone());
        }

        var existing = events.SingleOrDefault(e => e["id"]!.GetValue<string>() == parts[5]);
        if (existing is null)
        {
            return Json(new JsonObject { ["error"] = new JsonObject { ["message"] = "Not Found" } }, HttpStatusCode.NotFound);
        }

        if (request.Method == HttpMethod.Delete)
        {
            events.Remove(existing);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        foreach (var (key, value) in JsonNode.Parse(body!)!.AsObject())
        {
            existing[key] = value?.DeepClone();
        }

        existing["etag"] = $"\"e{++_sequence}\"";
        return Json(existing.DeepClone());
    }

    /// <summary>Termin, wie ihn Google liefert.</summary>
    public static JsonObject Event(string id, string title, string start, string end) => new()
    {
        ["id"] = id, ["iCalUID"] = $"{id}@google.com", ["etag"] = $"\"{id}-1\"", ["status"] = "confirmed", ["summary"] = title,
        ["updated"] = "2026-10-01T08:00:00.000Z",
        ["start"] = new JsonObject { ["dateTime"] = start, ["timeZone"] = "Europe/Berlin" },
        ["end"] = new JsonObject { ["dateTime"] = end, ["timeZone"] = "Europe/Berlin" },
    };
}

/// <summary>Google Kalender: Einrichtung durch den Administrator, Verbindung je Benutzer (OAuth), Import und beidseitiger Abgleich.</summary>
public sealed class GoogleCalendarTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly int[] Thirty = [30];

    private readonly FakeGoogle _google = new();
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres, null,
        services => services.AddHttpClient(GoogleCalendarClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _google));

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        _google.Dispose();
    }

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static Task<List<CalendarOccurrence>> EventsAsync(HttpClient client) =>
        client.GetFromJsonAsync<List<CalendarOccurrence>>("/api/v1/calendar/events?from=2026-11-01&to=2026-11-30", TestJson.Options, Ct)!;

    [Fact]
    public async Task NotConfigured_ConnectRefused_SettingsValidated_WorkerHasNoAccess()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        using var worker = await _factory.CreateClientAsAsync("lukas", StandardRoles.SiteWorkerId);
        var status = await SendAsync<GoogleCalendarStatus>(worker, HttpMethod.Get, "/api/v1/calendar/google/status");
        status.Available.ShouldBeFalse();
        using var connect = await worker.PostAsync(new Uri("/api/v1/calendar/google/connect", UriKind.Relative), null, Ct);
        connect.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await connect.Content.ReadAsStringAsync(Ct)).ShouldContain("GOOGLE_NOT_CONFIGURED");
        using var forbidden = await worker.GetAsync(new Uri("/api/v1/calendar/google/settings", UriKind.Relative), Ct);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var wrong = await office.PutAsJsonAsync("/api/v1/calendar/google/settings", new { clientId = "falsch", clientSecret = "x", enabled = true }, Ct);
        wrong.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var incomplete = await office.PutAsJsonAsync("/api/v1/calendar/google/settings",
            new { clientId = "123-demo.apps.googleusercontent.com", clientSecret = (string?)null, enabled = true }, Ct);
        incomplete.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var settings = await SendAsync<GoogleCalendarSettingsResponse>(office, HttpMethod.Get, "/api/v1/calendar/google/settings");
        settings.RedirectUri.ShouldEndWith("/api/v1/public/calendar/google/callback");
        _google.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Connect_ImportAndTwoWaySync_LocalChangesReachGoogle_DeletionsBothWays_Disconnect()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var settings = await SendAsync<GoogleCalendarSettingsResponse>(office, HttpMethod.Put, "/api/v1/calendar/google/settings",
            new { clientId = "123-demo.apps.googleusercontent.com", clientSecret = "demo-geheimnis", enabled = true });
        settings.Configured.ShouldBeTrue();
        settings.SecretSet.ShouldBeTrue();
        _google.Events["demo@example.com"].Add(FakeGoogle.Event("kunde1", "Kundentermin Musterhaus", "2026-11-04T09:00:00+01:00", "2026-11-04T10:00:00+01:00"));

        // Anmeldung bei Google: Server liefert die Adresse, Google leitet mit Code und Zustand zurück.
        var connect = await SendAsync<GoogleConnectResponse>(office, HttpMethod.Post, "/api/v1/calendar/google/connect");
        connect.AuthorizationUrl.ShouldStartWith("https://accounts.google.com/o/oauth2/v2/auth?client_id=123-demo.apps.googleusercontent.com");
        connect.AuthorizationUrl.ShouldContain("access_type=offline");
        var state = Uri.UnescapeDataString(connect.AuthorizationUrl.Split("state=")[1]);
        using var browser = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using (var expired = await browser.GetAsync(new Uri("/api/v1/public/calendar/google/callback?code=abc&state=manipuliert", UriKind.Relative), Ct))
        {
            expired.Headers.Location!.ToString().ShouldBe("/kalender?google=abgelaufen");
        }

        using (var callback = await browser.GetAsync(new Uri($"/api/v1/public/calendar/google/callback?code=abc&state={Uri.EscapeDataString(state)}", UriKind.Relative), Ct))
        {
            callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
            callback.Headers.Location!.ToString().ShouldBe("/kalender?google=verbunden");
        }

        var status = await SendAsync<GoogleCalendarStatus>(office, HttpMethod.Get, "/api/v1/calendar/google/status");
        status.Connected.ShouldBeTrue();
        status.Email.ShouldBe("demo@example.com");
        var list = await SendAsync<List<GoogleCalendarListEntry>>(office, HttpMethod.Get, "/api/v1/calendar/google/calendars");
        list.Select(c => c.Name).ShouldBe(["Demo", "Feiertage in Deutschland"]);
        list[1].Writable.ShouldBeFalse();

        var links = await SendAsync<List<GoogleCalendarLinkResponse>>(office, HttpMethod.Put, "/api/v1/calendar/google/links", new
        {
            links = new[] { new { googleCalendarId = "demo@example.com", name = "Demo", targetCalendarId = (Guid?)null, mode = "twoWay" } },
        });
        var link = links.ShouldHaveSingleItem();
        link.TargetCalendarName.ShouldBe("Google: Demo");
        await SendAsync<List<GoogleLinkResult>>(office, HttpMethod.Post, "/api/v1/calendar/google/sync");
        var imported = (await EventsAsync(office)).ShouldHaveSingleItem();
        imported.Title.ShouldBe("Kundentermin Musterhaus");
        imported.CalendarId.ShouldBe(link.TargetCalendarId);
        imported.Start.ShouldBe(new DateTime(2026, 11, 4, 9, 0, 0));
        _google.Requests.ShouldNotContain(r => r.Method == HttpMethod.Post && r.Url.EndsWith("/events", StringComparison.Ordinal),
            "Importierte Termine werden nicht zurückgeschrieben.");

        // Neuer Termin in EstrichONE geht nach Google; Änderung wird gepatcht.
        var id = Guid.CreateVersion7();
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = link.TargetCalendarId, title = "Aufmaß Hallenboden", kind = "siteVisit", allDay = false, start = "2026-11-05T13:00:00", end = "2026-11-05T14:00:00",
            reminderMinutes = Thirty,
        });
        await SendAsync<List<GoogleLinkResult>>(office, HttpMethod.Post, "/api/v1/calendar/google/sync");
        var inserted = _google.Events["demo@example.com"].Single(e => e["summary"]!.GetValue<string>() == "Aufmaß Hallenboden");
        inserted["start"]!["dateTime"]!.GetValue<string>().ShouldBe("2026-11-05T13:00:00");
        inserted["reminders"]!["overrides"]![0]!["minutes"]!.GetValue<int>().ShouldBe(30);
        var googleId = inserted["id"]!.GetValue<string>();

        var current = await SendAsync<CalendarEventDetail>(office, HttpMethod.Get, $"/api/v1/calendar/events/{id}");
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = link.TargetCalendarId, title = "Aufmaß Hallenboden (verschoben)", kind = "siteVisit", allDay = false,
            start = "2026-11-05T15:00:00", end = "2026-11-05T16:00:00", expectedVersion = current.Version,
        });
        var requests = _google.Requests.Count;
        await SendAsync<List<GoogleLinkResult>>(office, HttpMethod.Post, "/api/v1/calendar/google/sync");
        _google.Requests.Skip(requests).ShouldContain(r => r.Method == HttpMethod.Patch && r.Url.EndsWith($"/events/{googleId}", StringComparison.Ordinal));
        _google.Events["demo@example.com"].Single(e => e["id"]!.GetValue<string>() == googleId)["summary"]!.GetValue<string>()
            .ShouldBe("Aufmaß Hallenboden (verschoben)");

        // Unverändert: kein weiterer Schreibzugriff.
        requests = _google.Requests.Count;
        await SendAsync<List<GoogleLinkResult>>(office, HttpMethod.Post, "/api/v1/calendar/google/sync");
        _google.Requests.Skip(requests).ShouldAllBe(r => r.Method == HttpMethod.Get || r.Method == HttpMethod.Post && r.Url.Contains("/token", StringComparison.Ordinal));

        // In Google gelöscht: verschwindet in EstrichONE. In EstrichONE gelöscht: wird in Google gelöscht.
        _google.Changes.Add(new JsonObject { ["id"] = "kunde1", ["status"] = "cancelled" });
        await SendAsync<List<GoogleLinkResult>>(office, HttpMethod.Post, "/api/v1/calendar/google/sync");
        (await EventsAsync(office)).Select(e => e.Title).ShouldBe(["Aufmaß Hallenboden (verschoben)"]);
        using (var deleted = await office.DeleteAsync(new Uri($"/api/v1/calendar/events/{id}", UriKind.Relative), Ct))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await SendAsync<List<GoogleLinkResult>>(office, HttpMethod.Post, "/api/v1/calendar/google/sync");
        _google.Requests.ShouldContain(r => r.Method == HttpMethod.Delete && r.Url.EndsWith($"/events/{googleId}", StringComparison.Ordinal));
        _google.Events["demo@example.com"].ShouldNotContain(e => e["id"]!.GetValue<string>() == googleId);

        // Hintergrundabgleich läuft ohne Fehler; Trennen widerruft den Zugang, die Termine bleiben.
        await GoogleCalendarWorker.RunOnceAsync(_factory.Services.GetRequiredService<IServiceScopeFactory>(), Ct);
        using (var disconnect = await office.DeleteAsync(new Uri("/api/v1/calendar/google/connection", UriKind.Relative), Ct))
        {
            disconnect.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        _google.Requests.ShouldContain(r => r.Url.EndsWith("/revoke", StringComparison.Ordinal));
        (await SendAsync<GoogleCalendarStatus>(office, HttpMethod.Get, "/api/v1/calendar/google/status")).Connected.ShouldBeFalse();
    }
}
