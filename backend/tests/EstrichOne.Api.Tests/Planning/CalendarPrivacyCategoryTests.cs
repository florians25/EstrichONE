using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Sichtbarkeit und Kategorien im Kalender: Kalender sind für alle sichtbar, nur ausdrücklich private sieht allein der Besitzer.
/// Private Kalender und ihre Termine tauchen bei anderen nirgends auf (Liste, Termine, Suche, Einzelabruf, Abonnement, Echtzeit,
/// Freigaben). Kategorien mit Farbe pflegt, wer Kalender verwalten darf; Farbe der Kachel: eigene, sonst Kategorie, sonst Kalender.
/// </summary>
public sealed class CalendarPrivacyCategoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string url, object body)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) }, Ct);
        return response.StatusCode;
    }

    private static async Task<List<CalendarResponse>> CalendarsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<CalendarResponse>>("/api/v1/calendar/calendars", TestJson.Options, Ct))!;

    private static async Task<List<CalendarOccurrence>> EventsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<CalendarOccurrence>>("/api/v1/calendar/events?from=2026-11-01&to=2026-11-30", TestJson.Options, Ct))!;

    private static async Task<List<CalendarOccurrence>> SearchAsync(HttpClient client, string q) =>
        (await client.GetFromJsonAsync<List<CalendarOccurrence>>($"/api/v1/calendar/search?q={q}&from=2026-10-01&to=2026-12-31", TestJson.Options, Ct))!;

    private async Task<HttpClient> LoginAsync(string userName)
    {
        var client = _factory.CreateClient();
        return client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
    }

    private static List<CalendarChange> Drain(System.Threading.Channels.ChannelReader<CalendarChange> reader)
    {
        var list = new List<CalendarChange>();
        while (reader.TryRead(out var change))
        {
            list.Add(change);
        }

        return list;
    }

    [Fact]
    public async Task NewCalendar_VisibleToAll_PrivateCalendar_NeverReachesOthers()
    {
        var lukasUser = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        var annaUser = await _factory.CreateUserAsync("anna", roleIds: StandardRoles.SiteWorkerId);
        var bueroUser = await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        using var lukas = await LoginAsync("lukas");
        using var anna = await LoginAsync("anna");
        using var buero = await LoginAsync("buero");

        // Vorgabe: neuer Kalender ohne „Privat“ ist für alle sichtbar (lesen), bearbeiten nur der Besitzer.
        var team = Guid.CreateVersion7();
        var created = await SendAsync<CalendarResponse>(lukas, HttpMethod.Put, $"/api/v1/calendar/calendars/{team}",
            new { name = "Montage Lukas", color = "#188918", kind = "personal" });
        created.IsPrivate.ShouldBeFalse();
        await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = team, title = "Werkzeugausgabe", kind = "appointment", allDay = false, start = "2026-11-10T07:00:00", end = "2026-11-10T08:00:00",
        });
        var seen = (await CalendarsAsync(anna)).Single(c => c.Id == team);
        seen.Access.ShouldBe(CalendarAccess.Read);
        seen.IsPrivate.ShouldBeFalse();
        (await EventsAsync(anna)).ShouldContain(o => o.Title == "Werkzeugausgabe" && !o.CanEdit);
        (await StatusAsync(anna, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = team, title = "Fremd", kind = "appointment", allDay = false, start = "2026-11-10T09:00:00", end = "2026-11-10T10:00:00",
        })).ShouldBe(HttpStatusCode.Forbidden);

        // Ausdrücklich privat: nur der Besitzer, auch nicht Administratoren oder Büro.
        var hub = _factory.Services.GetRequiredService<CalendarHub>();
        var (annaConnection, annaChanges) = hub.Subscribe(annaUser.Id);
        var (bueroConnection, bueroChanges) = hub.Subscribe(bueroUser.Id);
        var (lukasConnection, lukasChanges) = hub.Subscribe(lukasUser.Id);
        var secret = Guid.CreateVersion7();
        (await SendAsync<CalendarResponse>(lukas, HttpMethod.Put, $"/api/v1/calendar/calendars/{secret}",
            new { name = "Privat Lukas", color = "#7800A4", kind = "personal", isPrivate = true })).IsPrivate.ShouldBeTrue();
        var secretEvent = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = secret, title = "Arzttermin Geheimsache", location = "Praxis", kind = "private", allDay = false,
            start = "2026-11-12T15:00:00", end = "2026-11-12T16:00:00",
        });

        Drain(lukasChanges).ShouldContain(c => c.Type == "event" && c.EventId == secretEvent.Id);
        Drain(annaChanges).ShouldBeEmpty();
        Drain(bueroChanges).ShouldBeEmpty();
        hub.Unsubscribe(annaUser.Id, annaConnection);
        hub.Unsubscribe(bueroUser.Id, bueroConnection);
        hub.Unsubscribe(lukasUser.Id, lukasConnection);

        foreach (var other in new[] { anna, buero })
        {
            (await CalendarsAsync(other)).ShouldNotContain(c => c.Id == secret);
            (await EventsAsync(other)).ShouldNotContain(o => o.EventId == secretEvent.Id);
            (await SearchAsync(other, "Geheimsache")).ShouldBeEmpty();
            (await StatusAsync(other, HttpMethod.Get, $"/api/v1/calendar/events/{secretEvent.Id}")).ShouldBe(HttpStatusCode.NotFound);
            (await StatusAsync(other, HttpMethod.Post, $"/api/v1/calendar/events/{secretEvent.Id}/move",
                new { start = "2026-11-13T15:00:00", end = "2026-11-13T16:00:00", allDay = false })).ShouldBe(HttpStatusCode.NotFound);
            (await StatusAsync(other, HttpMethod.Delete, $"/api/v1/calendar/events/{secretEvent.Id}")).ShouldBe(HttpStatusCode.NotFound);
            (await StatusAsync(other, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarId = secret })).ShouldBe(HttpStatusCode.NotFound);
            (await StatusAsync(other, HttpMethod.Put, $"/api/v1/calendar/calendars/{secret}",
                new { name = "Übernommen", color = "#AA0808", kind = "personal" })).ShouldBe(HttpStatusCode.Forbidden);
            (await StatusAsync(other, HttpMethod.Put, $"/api/v1/calendar/preferences/{secret}", new { hidden = false })).ShouldBe(HttpStatusCode.NotFound);
        }

        (await SearchAsync(lukas, "Geheimsache")).ShouldHaveSingleItem();

        // Abonnement des Besitzers enthält den Termin, eines anderen Kalenders nicht.
        var feed = await SendAsync<CalendarFeedResponse>(lukas, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarId = secret });
        var token = feed.Url!.Split('/').Last();
        using var anonymous = _factory.CreateClient();
        (await anonymous.GetStringAsync($"/api/v1/public/calendar-feeds/{token}", Ct)).ShouldContain("Geheimsache");
        var teamFeed = await SendAsync<CalendarFeedResponse>(anna, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarId = team });
        (await anonymous.GetStringAsync($"/api/v1/public/calendar-feeds/{teamFeed.Url!.Split('/').Last()}", Ct)).ShouldNotContain("Geheimsache");

        // Private Kalender lassen sich nicht freigeben; wird ein Kalender privat, entfallen seine Freigaben.
        (await StatusAsync(lukas, HttpMethod.Put, $"/api/v1/calendar/calendars/{secret}/shares",
            new { shares = new[] { new { principalType = "user", principalId = annaUser.Id, access = "read" } } })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        await SendAsync<List<CalendarShareEntry>>(lukas, HttpMethod.Put, $"/api/v1/calendar/calendars/{team}/shares",
            new { shares = new[] { new { principalType = "user", principalId = annaUser.Id, access = "edit" } } });
        (await CalendarsAsync(anna)).Single(c => c.Id == team).Access.ShouldBe(CalendarAccess.Edit);
        await SendAsync<CalendarResponse>(lukas, HttpMethod.Put, $"/api/v1/calendar/calendars/{team}",
            new { name = "Montage Lukas", color = "#188918", kind = "personal", isPrivate = true });
        (await CalendarsAsync(anna)).ShouldNotContain(c => c.Id == team);
        (await EventsAsync(anna)).ShouldNotContain(o => o.Title == "Werkzeugausgabe");
        (await anonymous.GetAsync($"/api/v1/public/calendar-feeds/{teamFeed.Url!.Split('/').Last()}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Konflikt in der Planung nennt keine Inhalte privater Termine.
        (await EventsAsync(buero)).ShouldNotContain(o => o.Title.Contains("Geheimsache", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Categories_DefaultsMaintainedByAdmins_EventColorFromCategory_Filter()
    {
        await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        using var lukas = await LoginAsync("lukas");
        using var buero = await LoginAsync("buero");

        var defaults = (await lukas.GetFromJsonAsync<List<CalendarCategoryResponse>>("/api/v1/calendar/categories", TestJson.Options, Ct))!;
        defaults.Select(c => c.Name).ShouldBe(["Baustelle", "Besprechung", "Büro", "Kundentermin", "Urlaub", "Privat"]);
        defaults.ShouldAllBe(c => c.IsActive && c.Color.StartsWith('#'));

        // Pflegen nur mit „Kalender verwalten“; Farbe nur aus der Palette.
        var trade = Guid.CreateVersion7();
        (await StatusAsync(lukas, HttpMethod.Put, $"/api/v1/calendar/categories/{trade}", new { name = "Messe", color = "#C0399F" })).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(buero, HttpMethod.Put, $"/api/v1/calendar/categories/{trade}", new { name = "Messe", color = "#123456" }))
            .ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(buero, HttpMethod.Put, $"/api/v1/calendar/categories/{trade}", new { name = "baustelle", color = "#C0399F" }))
            .ShouldBe(HttpStatusCode.UnprocessableEntity);
        var messe = await SendAsync<CalendarCategoryResponse>(buero, HttpMethod.Put, $"/api/v1/calendar/categories/{trade}",
            new { name = "Messe", color = "#c0399f", sortOrder = 70 });
        messe.Color.ShouldBe("#C0399F");

        // Termin mit Kategorie: Kategoriefarbe, eigene Farbe hat Vorrang (Auswertung in den Clients).
        var own = (await CalendarsAsync(lukas)).Single(c => c.Kind == CalendarKind.Personal && c.Access == CalendarAccess.Manage);
        var detail = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = own.Id, title = "Fachmesse Boden", kind = "appointment", allDay = true, start = "2026-11-18T00:00:00", end = "2026-11-19T00:00:00",
            categoryId = trade,
        });
        detail.CategoryId.ShouldBe(trade);
        detail.CategoryColor.ShouldBe("#C0399F");
        var occurrence = (await EventsAsync(lukas)).Single(o => o.EventId == detail.Id);
        occurrence.CategoryName.ShouldBe("Messe");
        occurrence.CategoryColor.ShouldBe("#C0399F");
        occurrence.Color.ShouldBeNull();
        (await StatusAsync(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = own.Id, title = "Ohne", kind = "appointment", allDay = true, start = "2026-11-18T00:00:00", end = "2026-11-19T00:00:00",
            categoryId = Guid.CreateVersion7(),
        })).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Filter je Benutzer: Kategorie ausblenden.
        (await StatusAsync(lukas, HttpMethod.Put, $"/api/v1/calendar/preferences/category:{trade}", new { hidden = true })).ShouldBe(HttpStatusCode.NoContent);
        (await lukas.GetFromJsonAsync<List<CalendarCategoryResponse>>("/api/v1/calendar/categories", TestJson.Options, Ct))!
            .Single(c => c.Id == trade).Hidden.ShouldBeTrue();
        (await buero.GetFromJsonAsync<List<CalendarCategoryResponse>>("/api/v1/calendar/categories", TestJson.Options, Ct))!
            .Single(c => c.Id == trade).Hidden.ShouldBeFalse();
        (await StatusAsync(lukas, HttpMethod.Put, $"/api/v1/calendar/preferences/category:{Guid.CreateVersion7()}", new { hidden = true }))
            .ShouldBe(HttpStatusCode.NotFound);

        // Inaktiv: nicht mehr in der Auswahl, mit all=true weiter sichtbar; löschen entfernt nur die Zuordnung.
        await SendAsync<CalendarCategoryResponse>(buero, HttpMethod.Put, $"/api/v1/calendar/categories/{trade}",
            new { name = "Messe", color = "#C0399F", sortOrder = 70, isActive = false });
        (await lukas.GetFromJsonAsync<List<CalendarCategoryResponse>>("/api/v1/calendar/categories", TestJson.Options, Ct))!.ShouldNotContain(c => c.Id == trade);
        (await buero.GetFromJsonAsync<List<CalendarCategoryResponse>>("/api/v1/calendar/categories?all=true", TestJson.Options, Ct))!
            .Single(c => c.Id == trade).UsageCount.ShouldBe(1);
        (await StatusAsync(buero, HttpMethod.Delete, $"/api/v1/calendar/categories/{trade}")).ShouldBe(HttpStatusCode.NoContent);
        var after = (await EventsAsync(lukas)).Single(o => o.EventId == detail.Id);
        after.CategoryId.ShouldBeNull();
        after.Title.ShouldBe("Fachmesse Boden");
    }
}
