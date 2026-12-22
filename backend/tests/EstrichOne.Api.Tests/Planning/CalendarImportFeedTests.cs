using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Externe Kalender: nur noch einmaliger Import (.ics-Datei oder einmal abgerufene Adresse, Zeitzonen, Dubletten) und
/// das Abonnement nach außen (mehrere Kalender, eigene Einsätze, Rechte wie in der Kalenderansicht, Widerruf, neue
/// Adresse, Zeitraum, Zwischenspeicher, Ratenbegrenzung und RFC-5545-Format).
/// </summary>
public sealed class CalendarImportFeedTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly string[] VacationOnly = ["urlaub@example.org"];

    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static string Crlf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), ICalendarFormat.Berlin).DateTime);

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static async Task<(HttpStatusCode Status, string Body)> StatusAsync(HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) }, Ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<List<CalendarResponse>> CalendarsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<CalendarResponse>>("/api/v1/calendar/calendars", TestJson.Options, Ct))!;

    private static async Task<Guid> PersonalAsync(HttpClient client) =>
        (await CalendarsAsync(client)).Single(c => c.Kind == CalendarKind.Personal && c.Access == CalendarAccess.Manage).Id;

    private static Task<CalendarEventDetail> EventAsync(HttpClient client, Guid calendarId, string title, DateTime start, bool allDay = false) =>
        SendAsync<CalendarEventDetail>(client, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId, title, kind = "appointment", allDay,
            start = start.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
            end = (allDay ? start.AddDays(1) : start.AddHours(1)).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
        });

    private static string PathOf(CalendarFeedResponse feed) => new Uri(feed.Url!).AbsolutePath;

    private async Task<HttpClient> LoginAsync(string userName)
    {
        var client = _factory.CreateClient();
        return client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
    }

    private const string Outlook = """
        BEGIN:VCALENDAR
        PRODID:-//Microsoft Corporation//Outlook 16.0 MIMEDIR//EN
        VERSION:2.0
        X-WR-CALNAME:Kalender Büro
        BEGIN:VTIMEZONE
        TZID:W. Europe Standard Time
        BEGIN:STANDARD
        DTSTART:16011028T030000
        RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=10
        TZOFFSETFROM:+0200
        TZOFFSETTO:+0100
        END:STANDARD
        BEGIN:DAYLIGHT
        DTSTART:16010325T020000
        RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=3
        TZOFFSETFROM:+0100
        TZOFFSETTO:+0200
        END:DAYLIGHT
        END:VTIMEZONE
        BEGIN:VEVENT
        UID:wien-1@example.org
        DTSTART;TZID="W. Europe Standard Time":20270115T083000
        DTEND;TZID="W. Europe Standard Time":20270115T093000
        SUMMARY:Besprechung Lieferant
        BEGIN:VALARM
        TRIGGER:-PT15M
        ACTION:DISPLAY
        DESCRIPTION:Erinnerung
        END:VALARM
        END:VEVENT
        BEGIN:VEVENT
        UID:newyork-1@example.org
        DTSTART;TZID=America/New_York:20270710T090000
        DTEND;TZID=America/New_York:20270710T100000
        SUMMARY:Videokonferenz Übersee
        END:VEVENT
        BEGIN:VEVENT
        UID:utc-sommer@example.org
        DTSTART:20270710T070000Z
        DTEND:20270710T080000Z
        SUMMARY:Sommerzeit aus UTC
        END:VEVENT
        BEGIN:VEVENT
        UID:urlaub@example.org
        DTSTART;VALUE=DATE:20270801
        DTEND;VALUE=DATE:20270804
        SUMMARY:Betriebsurlaub
        END:VEVENT
        BEGIN:VEVENT
        UID:komplex@example.org
        DTSTART;TZID=Europe/Berlin:20270104T070000
        DTEND;TZID=Europe/Berlin:20270104T080000
        RRULE:FREQ=MONTHLY;BYDAY=MO;BYSETPOS=1;COUNT=6
        SUMMARY:Monatsrunde
        END:VEVENT
        BEGIN:VEVENT
        UID:stuendlich@example.org
        DTSTART:20270105T070000Z
        DTEND:20270105T073000Z
        RRULE:FREQ=HOURLY;COUNT=3
        SUMMARY:Stündlich
        END:VEVENT
        BEGIN:VEVENT
        UID:abgesagt@example.org
        DTSTART:20270106T070000Z
        DTEND:20270106T073000Z
        STATUS:CANCELLED
        SUMMARY:Abgesagt
        END:VEVENT
        END:VCALENDAR
        """;

    [Fact]
    public async Task Import_TimeZonesAllDayRecurrence_DuplicatesSkippedOrUpdated_NoConnectionAfterwards()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var personal = await PersonalAsync(office);
        var content = Crlf(Outlook);

        var preview = await SendAsync<CalendarImportPreview>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal}/import/preview", new { content });
        preview.Name.ShouldBe("Kalender Büro");
        preview.New.ShouldBe(6);
        preview.Skipped.ShouldBe(1, "abgesagte Termine werden nicht übernommen");
        CalendarImportItem Item(string uid) => preview.Items.Single(i => i.Uid == uid);
        Item("wien-1@example.org").Start.ShouldBe(new DateTime(2027, 1, 15, 8, 30, 0), "Windows-Zeitzone Mitteleuropa bleibt Wanduhrzeit");
        Item("newyork-1@example.org").Start.ShouldBe(new DateTime(2027, 7, 10, 15, 0, 0), "New York (Sommerzeit, UTC-4) nach Berlin (UTC+2)");
        Item("utc-sommer@example.org").Start.ShouldBe(new DateTime(2027, 7, 10, 9, 0, 0), "UTC im Sommer plus zwei Stunden");
        var vacation = Item("urlaub@example.org");
        vacation.AllDay.ShouldBeTrue();
        vacation.Start.ShouldBe(new DateTime(2027, 8, 1));
        vacation.End.ShouldBe(new DateTime(2027, 8, 4), "ganztägig bis einschließlich 3.8. (Ende ausschließlich)");
        Item("komplex@example.org").Warning.ShouldNotBeNull().ShouldContain("BYSETPOS");
        Item("stuendlich@example.org").Warning.ShouldNotBeNull().ShouldContain("nur der erste Termin");

        // Nur ausgewählte Termine übernehmen.
        var partial = await SendAsync<CalendarImportResult>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal}/import",
            new { content, uids = VacationOnly });
        partial.Created.ShouldBe(1);

        var result = await SendAsync<CalendarImportResult>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal}/import", new { content });
        result.Created.ShouldBe(5);
        result.Unchanged.ShouldBe(1, "der schon übernommene Urlaub ist eine Dublette");
        result.Warnings.ShouldContain(w => w.Contains("Monatsrunde", StringComparison.Ordinal));
        var events = (await office.GetFromJsonAsync<List<CalendarOccurrence>>("/api/v1/calendar/events?from=2027-08-01&to=2027-08-05", TestJson.Options, Ct))!;
        var urlaub = events.Single(e => e.Title == "Betriebsurlaub");
        urlaub.AllDay.ShouldBeTrue();

        // Erneuter Import mit geänderter Quelle: ohne „aktualisieren“ bleibt alles, mit „aktualisieren“ ändert sich nur der geänderte Termin.
        var changed = content.Replace("SUMMARY:Besprechung Lieferant", "SUMMARY:Besprechung Lieferant (verschoben)", StringComparison.Ordinal);
        var keep = await SendAsync<CalendarImportResult>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal}/import",
            new { content = changed, updateExisting = false });
        keep.Created.ShouldBe(0);
        keep.Updated.ShouldBe(0);
        var update = await SendAsync<CalendarImportResult>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal}/import", new { content = changed });
        update.Created.ShouldBe(0);
        update.Updated.ShouldBe(1);

        // Übernommene Termine sind normale Termine: bearbeitbar, ohne Verknüpfung zur Quelle.
        var imported = (await office.GetFromJsonAsync<List<CalendarOccurrence>>("/api/v1/calendar/events?from=2027-01-15&to=2027-01-16", TestJson.Options, Ct))!
            .Single(e => e.Title.StartsWith("Besprechung Lieferant", StringComparison.Ordinal));
        imported.CanEdit.ShouldBeTrue();

        // Die frühere Anbindung an einen externen Dienst gibt es nicht mehr.
        (await StatusAsync(office, HttpMethod.Get, "/api/v1/calendar/google/status")).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Import_OnlyIntoWritableCalendars()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var officeCalendar = await PersonalAsync(office);
        await _factory.CreateUserAsync("lukas", roleIds: TestRoles.FieldLeadId);
        using var worker = await LoginAsync("lukas");
        (await StatusAsync(worker, HttpMethod.Post, $"/api/v1/calendar/calendars/{officeCalendar}/import/preview", new { content = Crlf(Outlook) }))
            .Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ImportFromUrl_BlocksInternalAddressesByDefault()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var (status, body) = await StatusAsync(office, HttpMethod.Post, "/api/v1/calendar/import/fetch", new { url = "http://127.0.0.1:9/kalender.ics" });
        status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        body.ShouldContain("internen Netz");
        (await StatusAsync(office, HttpMethod.Post, "/api/v1/calendar/import/fetch", new { url = "ftp://example.org/kalender.ics" }))
            .Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(office, HttpMethod.Post, "/api/v1/calendar/import/fetch", new { url = "https://nutzer:geheim@example.org/kalender.ics" }))
            .Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("192.168.10.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("64:ff9b::a00:1", false)]
    [InlineData("64:ff9b::5db8:d822", true)]
    [InlineData("2002:c0a8:101::1", false)]
    [InlineData("93.184.216.34", true)]
    [InlineData("2606:4700::1111", true)]
    public void ImportFromUrl_OnlyPublicAddresses(string address, bool expected) =>
        CalendarUrlImport.IsPublic(IPAddress.Parse(address)).ShouldBe(expected);

    [Fact]
    public void ImportFromUrl_WebcalBecomesHttps() =>
        CalendarUrlImport.Normalize("webcal://kalender.example.org/abo.ics")!.ToString().ShouldBe("https://kalender.example.org/abo.ics");

    [Fact]
    public async Task ImportFromUrl_FetchesOnce_ThenPreviewAndImportLikeAFile()
    {
        await using var factory = await ApiFactory.CreateMigratedAsync(postgres,
            new Dictionary<string, string> { ["EstrichOne:Calendar:ImportAllowPrivateNetworks"] = "true" });
        var calls = 0;
        await using var source = await StartSourceAsync(() => Interlocked.Increment(ref calls));
        using var office = await factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var personal = (await CalendarsAsync(office)).Single(c => c.Kind == CalendarKind.Personal && c.Access == CalendarAccess.Manage).Id;

        var fetched = await SendAsync<CalendarImportFetchResponse>(office, HttpMethod.Post, "/api/v1/calendar/import/fetch",
            new { url = $"http://127.0.0.1:{source.Port}/kalender.ics" });
        fetched.Name.ShouldBe("Kalender Büro");
        fetched.Events.ShouldBe(7);
        var preview = await SendAsync<CalendarImportPreview>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal}/import/preview",
            new { content = fetched.Content });
        preview.New.ShouldBe(6);
        (await SendAsync<CalendarImportResult>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal}/import", new { content = fetched.Content }))
            .Created.ShouldBe(6);
        calls.ShouldBe(1, "kein Abonnement: die Adresse wird nur einmal abgerufen und nicht gespeichert");

        (await StatusAsync(office, HttpMethod.Post, "/api/v1/calendar/import/fetch", new { url = $"http://127.0.0.1:{source.Port}/fehlt.ics" }))
            .Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    private sealed class Source(WebApplication app, int port) : IAsyncDisposable
    {
        public int Port => port;

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static async Task<Source> StartSourceAsync(Action onCall)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        var app = builder.Build();
        app.Run(async context =>
        {
            if (context.Request.Path != "/kalender.ics")
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            onCall();
            context.Response.ContentType = "text/calendar; charset=utf-8";
            await context.Response.WriteAsync(Crlf(Outlook), Encoding.UTF8);
        });
        await app.StartAsync();
        return new Source(app, port);
    }

    [Fact]
    public async Task Feed_SeveralCalendarsAndOwnAssignments_RightsLikeCalendarView_RotateAndRevoke()
    {
        await _factory.CreateUserAsync("lukas", roleIds: TestRoles.FieldLeadId);
        var annaUser = await _factory.CreateUserAsync("anna", roleIds: StandardRoles.OfficeId);
        using var lukas = await LoginAsync("lukas");
        using var anna = await LoginAsync("anna");
        var day = Today.AddDays(7).ToDateTime(new TimeOnly(9, 0));

        // Lukas: ein sichtbarer persönlicher Kalender und ein privater.
        var team = Guid.CreateVersion7();
        await SendAsync<CalendarResponse>(lukas, HttpMethod.Put, $"/api/v1/calendar/calendars/{team}", new { name = "Montage Lukas", color = "#188918", kind = "personal" });
        var secret = Guid.CreateVersion7();
        await SendAsync<CalendarResponse>(lukas, HttpMethod.Put, $"/api/v1/calendar/calendars/{secret}",
            new { name = "Privat Lukas", color = "#7800A4", kind = "personal", isPrivate = true });
        await EventAsync(lukas, team, "Werkzeugausgabe", day);
        await EventAsync(lukas, secret, "Arzttermin Geheimsache", day.AddHours(3));

        // Anna (Büro): eigener Kalender, Lukas' sichtbarer Kalender und eigene Einsätze in einer Adresse.
        var own = await PersonalAsync(anna);
        await EventAsync(anna, own, "Angebot besprechen", day.AddDays(1));
        using (var created = await anna.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "Halle Nord", street = "Am Ring 1", city = "Landshut" }, Ct))
        {
            var bauakte = (await created.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
            await SendAsync<AssignmentView>(anna, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
            {
                bauakteId = bauakte.Id, day = Today.AddDays(3), activity = "Estrich einbringen", userIds = new[] { annaUser.Id },
                startTime = "07:00", endTime = "15:00",
            });
        }

        // Fremde private Kalender lassen sich nicht abonnieren, auch nicht versteckt in einer Liste.
        (await StatusAsync(anna, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarIds = new[] { own, secret } })).Status.ShouldBe(HttpStatusCode.NotFound);
        (await StatusAsync(anna, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarIds = Array.Empty<Guid>() })).Status
            .ShouldBe(HttpStatusCode.UnprocessableEntity);

        var feed = await SendAsync<CalendarFeedResponse>(anna, HttpMethod.Post, "/api/v1/calendar/feeds",
            new { calendarIds = new[] { own, team }, includePlanning = true, name = "Handy" });
        feed.Name.ShouldBe("Handy");
        feed.IncludePlanning.ShouldBeTrue();
        feed.CalendarIds.ShouldNotBeNull().ShouldBe([own, team], ignoreOrder: true);
        feed.Url.ShouldNotBeNull().ShouldEndWith(".ics");
        feed.WebcalUrl.ShouldNotBeNull().ShouldStartWith("webcal://");
        var token = feed.Url.Split('/').Last()[..^4];
        Convert.FromBase64String(token.Replace('-', '+').Replace('_', '/') + "=").Length.ShouldBe(32, "256 Bit Zufall");

        // In der Datenbank liegt nur der SHA-256 des Schlüssels.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var stored = await db.Set<CalendarFeed>().AsNoTracking().SingleAsync(f => f.Id == feed.Id, Ct);
            stored.TokenHash.ShouldBe(CalendarFeedEndpoints.Hash(token));
            stored.TokenHash.ShouldNotContain(token);
        }

        using var anonymous = _factory.CreateClient();
        var text = await anonymous.GetStringAsync(PathOf(feed), Ct);
        text.ShouldContain("SUMMARY:Angebot besprechen");
        text.ShouldContain("SUMMARY:Werkzeugausgabe");
        text.ShouldContain("Halle Nord");
        text.ShouldContain("LOCATION:Am Ring 1\\, Landshut");
        text.ShouldNotContain("Geheimsache");
        text.ShouldContain("X-WR-CALNAME:Handy");

        // Liste: Adresse nicht mehr abrufbar, Namen der Kalender sichtbar.
        var listed = (await anna.GetFromJsonAsync<List<CalendarFeedResponse>>("/api/v1/calendar/feeds", TestJson.Options, Ct))!.ShouldHaveSingleItem();
        listed.Url.ShouldBeNull();
        listed.CalendarNames.ShouldNotBeNull().ShouldContain("Montage Lukas");

        // Wird Lukas' Kalender privat, verschwindet er aus Annas Abonnement; der Rest bleibt.
        await SendAsync<CalendarResponse>(lukas, HttpMethod.Put, $"/api/v1/calendar/calendars/{team}",
            new { name = "Montage Lukas", color = "#188918", kind = "personal", isPrivate = true });
        var after = await anonymous.GetStringAsync(PathOf(feed), Ct);
        after.ShouldNotContain("Werkzeugausgabe");
        after.ShouldContain("Angebot besprechen");

        // Neue Adresse: die alte gilt sofort nicht mehr.
        var rotated = await SendAsync<CalendarFeedResponse>(anna, HttpMethod.Post, $"/api/v1/calendar/feeds/{feed.Id}/rotate");
        rotated.Id.ShouldBe(feed.Id);
        rotated.Url.ShouldNotBe(feed.Url);
        (await anonymous.GetAsync(PathOf(feed), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await anonymous.GetAsync(PathOf(rotated), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Andere Benutzer können fremde Adressen weder neu erzeugen noch widerrufen.
        (await StatusAsync(lukas, HttpMethod.Post, $"/api/v1/calendar/feeds/{feed.Id}/rotate")).Status.ShouldBe(HttpStatusCode.NotFound);
        (await StatusAsync(lukas, HttpMethod.Delete, $"/api/v1/calendar/feeds/{feed.Id}")).Status.ShouldBe(HttpStatusCode.NotFound);

        // Widerruf: dieselbe Antwort wie bei einer geratenen Adresse.
        (await StatusAsync(anna, HttpMethod.Delete, $"/api/v1/calendar/feeds/{feed.Id}")).Status.ShouldBe(HttpStatusCode.NoContent);
        using var revoked = await anonymous.GetAsync(PathOf(rotated), Ct);
        using var guessed = await anonymous.GetAsync($"/api/v1/public/calendar-feeds/{CalendarFeedEndpoints.NewToken()}.ics", Ct);
        using var malformed = await anonymous.GetAsync("/api/v1/public/calendar-feeds/kurz", Ct);
        foreach (var response in new[] { revoked, guessed, malformed })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            var body = await response.Content.ReadAsStringAsync(Ct);
            body.ShouldNotContain("detail", customMessage: "keine Einzelheiten, warum die Adresse ungültig ist");
            body.ShouldNotContain("Kalender");
        }
    }

    [Fact]
    public async Task Feed_TimeWindow_CacheHeaders_NotModified()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var personal = await PersonalAsync(office);
        var noon = new TimeOnly(12, 0);
        await EventAsync(office, personal, "Vor fünf Monaten", Today.AddMonths(-5).ToDateTime(noon));
        await EventAsync(office, personal, "Vor zwei Monaten", Today.AddMonths(-2).ToDateTime(noon));
        await EventAsync(office, personal, "In elf Monaten", Today.AddMonths(11).ToDateTime(noon));
        await EventAsync(office, personal, "In dreizehn Monaten", Today.AddMonths(13).ToDateTime(noon));
        var feed = await SendAsync<CalendarFeedResponse>(office, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarIds = new[] { personal } });

        using var anonymous = _factory.CreateClient();
        using var response = await anonymous.GetAsync(PathOf(feed), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync(Ct);
        text.ShouldContain("Vor zwei Monaten");
        text.ShouldContain("In elf Monaten");
        text.ShouldNotContain("Vor fünf Monaten");
        text.ShouldNotContain("In dreizehn Monaten");
        response.Headers.CacheControl!.Private.ShouldBeTrue();
        response.Headers.CacheControl.MaxAge.ShouldBe(TimeSpan.FromMinutes(15));
        var etag = response.Headers.ETag.ShouldNotBeNull();

        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        using var conditional = new HttpRequestMessage(HttpMethod.Get, PathOf(feed));
        conditional.Headers.IfNoneMatch.Add(etag);
        using var notModified = await anonymous.SendAsync(conditional, Ct);
        notModified.StatusCode.ShouldBe(HttpStatusCode.NotModified, "unveränderter Kalender trotz neuem DTSTAMP");

        await EventAsync(office, personal, "Neu dazu", Today.AddDays(2).ToDateTime(noon));
        using var again = new HttpRequestMessage(HttpMethod.Get, PathOf(feed));
        again.Headers.IfNoneMatch.Add(etag);
        (await anonymous.SendAsync(again, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Feed_RateLimitedPerAddress()
    {
        await using var factory = await ApiFactory.CreateMigratedAsync(postgres,
            new Dictionary<string, string> { ["EstrichOne:Calendar:FeedRequestsPerMinute"] = "3" });
        using var anonymous = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            using var response = await anonymous.GetAsync($"/api/v1/public/calendar-feeds/{CalendarFeedEndpoints.NewToken()}.ics", Ct);
            statuses.Add(response.StatusCode);
        }

        statuses.ShouldBe([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests]);
    }

    [Fact]
    public void Format_Rfc5545_CrlfFoldingEscapingTimezone()
    {
        var title = "Estrich einbringen, Treppenhaus; Halle \\ Nord mit Überlänge für die Zeilenfaltung nach fünfundsiebzig Oktetten äöü ÄÖÜ ß";
        var description = "Zeile eins\nZeile zwei, mit Komma; und Semikolon";
        var ics = ICalendarFormat.Write("Büro, Lager", [
            new IcsOutputEvent("a1@estrichone", title, description, "Musterstraße 1, 84028 Landshut",
                new DateTime(2027, 3, 26, 7, 0, 0), new DateTime(2027, 3, 29, 9, 0, 0), false,
                new IcsRecurrence(RecurrenceFrequency.Weekly, 1, [DayOfWeek.Monday, DayOfWeek.Friday], new DateOnly(2027, 6, 30), null),
                [new DateOnly(2027, 4, 5)], new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            new IcsOutputEvent("a2@estrichone", "Betriebsurlaub", null, null, new DateTime(2027, 8, 2), new DateTime(2027, 8, 7), true, null, [],
                new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)),
        ], new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.Zero));

        ics.ShouldStartWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n");
        ics.ShouldEndWith("END:VCALENDAR\r\n");
        ics.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain("\n", customMessage: "nur CRLF als Zeilenende");
        ics.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain("\r");
        var lines = ics.Split("\r\n")[..^1];
        foreach (var line in lines)
        {
            Encoding.UTF8.GetByteCount(line).ShouldBeLessThanOrEqualTo(75, line);
        }

        lines.ShouldContain(l => l.StartsWith(' '), "lange Zeilen sind gefaltet");
        ics.ShouldContain("BEGIN:VTIMEZONE\r\nTZID:Europe/Berlin\r\n");
        ics.ShouldContain("DTSTART;TZID=Europe/Berlin:20270326T070000\r\n");
        ics.ShouldContain("RRULE:FREQ=WEEKLY;BYDAY=MO,FR;UNTIL=20270630T215959Z\r\n", customMessage: "UNTIL in UTC (Sommerzeit)");
        ics.ShouldContain("EXDATE;TZID=Europe/Berlin:20270405T070000\r\n");
        ics.ShouldContain("DTSTART;VALUE=DATE:20270802\r\nDTEND;VALUE=DATE:20270807\r\n");
        ics.ShouldContain("DTSTAMP:20270102T100000Z\r\n");
        ics.ShouldContain("X-WR-CALNAME:Büro\\, Lager\r\n");

        // Entfalten ergibt den maskierten Text; erneutes Lesen den ursprünglichen.
        var unfolded = ics.Replace("\r\n ", string.Empty, StringComparison.Ordinal);
        unfolded.ShouldContain("SUMMARY:Estrich einbringen\\, Treppenhaus\\; Halle \\\\ Nord");
        unfolded.ShouldContain("DESCRIPTION:Zeile eins\\nZeile zwei\\, mit Komma\\; und Semikolon");
        var parsed = ICalendarFormat.Parse(ics);
        parsed.Events.Count.ShouldBe(2);
        parsed.Events[0].Title.ShouldBe(title);
        parsed.Events[0].Description.ShouldBe(description);
        parsed.Events[0].Start.ShouldBe(new DateTime(2027, 3, 26, 7, 0, 0));
        parsed.Events[0].ExceptionDates.ShouldBe([new DateOnly(2027, 4, 5)]);
        parsed.Events[1].AllDay.ShouldBeTrue();
        parsed.Name.ShouldBe("Büro, Lager");
    }
}
