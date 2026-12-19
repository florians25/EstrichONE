using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Notifications;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Kalender als Ersatz für Google Kalender: Freigaben und eingeschränkte Kalender, Sichtbarkeit je Benutzer, Ebenen
/// (Baustellenplanung), Einladungen mit Zu- und Absage, parallele Änderungen, Suche, Import (.ics) mit Dubletten,
/// Abonnement-Adressen, Erinnerungen und Offline-Änderungen über den Sync.
/// </summary>
public sealed class CalendarCollaborationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly string[] Planner = ["planer@example.com"];
    private static readonly string[] NoMail = ["keine-mail"];
    private static readonly int[] ThirtyFifteen = [30, 15];
    private static readonly int[] Thirty = [30];
    private static readonly int[] Ten = [10];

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

    private static Task<List<CalendarOccurrence>> EventsAsync(HttpClient client, string from, string to) =>
        client.GetFromJsonAsync<List<CalendarOccurrence>>($"/api/v1/calendar/events?from={from}&to={to}", TestJson.Options, Ct)!;

    /// <summary>Einladungen und Zusagen ein- oder ausschalten (Einstellungen › Kalender, Standard aus).</summary>
    private static async Task SetInvitationsAsync(HttpClient admin, bool on)
    {
        var current = (await admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        var settings = current["settings"]!.AsObject();
        settings["calendar"] = new JsonObject { ["invitationsEnabled"] = on };
        using var saved = await admin.PutAsJsonAsync("/api/v1/settings",
            new JsonObject { ["settings"] = settings.DeepClone(), ["version"] = current["version"]!.DeepClone() }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    private async Task<HttpClient> LoginAsync(string userName)
    {
        var client = _factory.CreateClient();
        return client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
    }

    [Fact]
    public async Task RestrictedCalendar_VisibleOnlyWithShare_EditShareAllowsWriting_PersonalShare()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        using var worker = await LoginAsync("lukas");

        var id = Guid.CreateVersion7();
        var board = await SendAsync<CalendarResponse>(office, HttpMethod.Put, $"/api/v1/calendar/calendars/{id}", new
        {
            name = "Geschäftsleitung", color = "#7800A4", kind = "shared", restricted = true,
        });
        board.Access.ShouldBe(CalendarAccess.Manage);
        board.Restricted.ShouldBeTrue();
        (await CalendarsAsync(worker)).ShouldNotContain(c => c.Id == id);

        // Monteure legen keine gemeinsamen Kalender an.
        (await StatusAsync(worker, HttpMethod.Put, $"/api/v1/calendar/calendars/{Guid.CreateVersion7()}", new { name = "Bauhof", color = "#AA0808", kind = "shared" }))
            .ShouldBe(HttpStatusCode.Forbidden);
        // Freigaben ändert nur, wer verwaltet.
        (await StatusAsync(worker, HttpMethod.Put, $"/api/v1/calendar/calendars/{id}/shares", new { shares = Array.Empty<object>() }))
            .ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);

        await SendAsync<List<CalendarShareEntry>>(office, HttpMethod.Put, $"/api/v1/calendar/calendars/{id}/shares", new
        {
            shares = new[] { new { principalType = "user", principalId = lukas.Id, access = "read" } },
        });
        var seen = (await CalendarsAsync(worker)).Single(c => c.Id == id);
        seen.Access.ShouldBe(CalendarAccess.Read);
        seen.CanEdit.ShouldBeFalse();
        (await StatusAsync(worker, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = id, title = "Termin", kind = "meeting", allDay = false, start = "2026-11-04T08:00:00", end = "2026-11-04T09:00:00",
        })).ShouldBe(HttpStatusCode.Forbidden);

        await SendAsync<List<CalendarShareEntry>>(office, HttpMethod.Put, $"/api/v1/calendar/calendars/{id}/shares", new
        {
            shares = new[] { new { principalType = "user", principalId = lukas.Id, access = "edit" } },
        });
        await SendAsync<CalendarEventDetail>(worker, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = id, title = "Abstimmung Lager", kind = "meeting", allDay = false, start = "2026-11-04T08:00:00", end = "2026-11-04T09:00:00",
        });
        var shares = (await office.GetFromJsonAsync<List<CalendarShareEntry>>($"/api/v1/calendar/calendars/{id}/shares", TestJson.Options, Ct))!;
        shares.ShouldHaveSingleItem().Name.ShouldBe(lukas.DisplayName);

        // Persönlicher Kalender des Monteurs: für alle lesbar, die Freigabe „bearbeiten“ hebt das Büro an.
        var own = (await CalendarsAsync(worker)).Single(c => c.Kind == CalendarKind.Personal && c.Access == CalendarAccess.Manage);
        await SendAsync<CalendarEventDetail>(worker, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = own.Id, title = "Arzttermin", kind = "private", allDay = false, start = "2026-11-05T15:00:00", end = "2026-11-05T16:00:00",
        });
        (await EventsAsync(office, "2026-11-05", "2026-11-05")).Single(o => o.Title == "Arzttermin").CanEdit.ShouldBeFalse();
        var buero = (await CalendarsAsync(office)).Single(c => c.Kind == CalendarKind.Personal && c.Access == CalendarAccess.Manage).OwnerUserId!.Value;
        await SendAsync<List<CalendarShareEntry>>(worker, HttpMethod.Put, $"/api/v1/calendar/calendars/{own.Id}/shares", new
        {
            shares = new[] { new { principalType = "user", principalId = buero, access = "edit" } },
        });
        var visible = (await EventsAsync(office, "2026-11-05", "2026-11-05")).Single(o => o.Title == "Arzttermin");
        visible.CanEdit.ShouldBeTrue();
    }

    [Fact]
    public async Task Preferences_HideCalendarAndLayer_OwnColor_OverlayShowsPlanningFilteredByCrew()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        using var worker = await LoginAsync("lukas");

        var layers = (await office.GetFromJsonAsync<List<CalendarLayerResponse>>("/api/v1/calendar/layers", TestJson.Options, Ct))!;
        layers.Select(l => l.Key).ShouldBe(["planning", "absences"]);
        layers[0].Hidden.ShouldBeFalse();
        layers[0].CanSeeAll.ShouldBeTrue();
        layers[1].Hidden.ShouldBeTrue();

        var firm = (await CalendarsAsync(office)).First(c => c.Name == "Firmenkalender");
        (await StatusAsync(office, HttpMethod.Put, $"/api/v1/calendar/preferences/{firm.Id}", new { hidden = true, color = "#AA0808" })).ShouldBe(HttpStatusCode.NoContent);
        var hidden = (await CalendarsAsync(office)).Single(c => c.Id == firm.Id);
        hidden.Hidden.ShouldBeTrue();
        hidden.DisplayColor.ShouldBe("#AA0808");
        hidden.Color.ShouldBe(firm.Color);
        (await CalendarsAsync(worker)).Single(c => c.Id == firm.Id).Hidden.ShouldBeFalse("Sichtbarkeit gilt je Benutzer.");
        (await StatusAsync(office, HttpMethod.Put, $"/api/v1/calendar/preferences/{firm.Id}", new { color = "rot" })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(office, HttpMethod.Put, "/api/v1/calendar/preferences/layer:absences", new { filter = "mine" })).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Einsätze: Kolonne Nord mit Lukas, Kolonne Süd ohne ihn.
        var north = Guid.CreateVersion7();
        var south = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{north}", new { name = "Kolonne Nord", memberUserIds = new[] { lukas.Id } });
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{south}", new { name = "Kolonne Süd" });
        using var created = await office.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "Halle Nord", city = "Landshut", street = "Werkstraße 1" }, Ct);
        var bauakte = (await created.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Id;
        await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = bauakte, day = "2026-11-04", startTime = "07:00:00", endTime = "12:00:00", activity = "Estrich einbringen", crewId = north,
            staffUserIds = new[] { lukas.Id },
        });
        await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = bauakte, day = "2026-11-04", activity = "Randdämmung", crewId = south,
        });

        var all = (await office.GetFromJsonAsync<CalendarOverlayResponse>("/api/v1/calendar/overlay?from=2026-11-02&to=2026-11-08", TestJson.Options, Ct))!;
        all.PlanningFilter.ShouldBe("all");
        all.Items.Count.ShouldBe(2);
        var timed = all.Items.Single(i => i.CrewId == north);
        timed.BauakteTitle.ShouldBe("Halle Nord");
        timed.AllDay.ShouldBeFalse();
        timed.Start.ShouldBe(new DateTime(2026, 11, 4, 7, 0, 0));
        all.Items.Single(i => i.CrewId == south).AllDay.ShouldBeTrue("Ohne Uhrzeit ganztägig.");

        var crew = (await office.GetFromJsonAsync<CalendarOverlayResponse>($"/api/v1/calendar/overlay?from=2026-11-02&to=2026-11-08&planning=crew:{south}", TestJson.Options, Ct))!;
        crew.Items.ShouldHaveSingleItem().Activity.ShouldBe("Randdämmung");

        (await StatusAsync(worker, HttpMethod.Put, "/api/v1/calendar/preferences/layer:planning", new { filter = "mine" })).ShouldBe(HttpStatusCode.NoContent);
        var mine = (await worker.GetFromJsonAsync<CalendarOverlayResponse>("/api/v1/calendar/overlay?from=2026-11-02&to=2026-11-08", TestJson.Options, Ct))!;
        mine.PlanningFilter.ShouldBe("mine");
        var item = mine.Items.ShouldHaveSingleItem();
        item.Mine.ShouldBeTrue();
        item.People.ShouldContain(p => p.Id == lukas.Id);

        // Ebene ausblenden: keine Einträge mehr, gilt auf allen Geräten.
        (await StatusAsync(office, HttpMethod.Put, "/api/v1/calendar/preferences/layer:planning", new { hidden = true })).ShouldBe(HttpStatusCode.NoContent);
        (await office.GetFromJsonAsync<CalendarOverlayResponse>("/api/v1/calendar/overlay?from=2026-11-02&to=2026-11-08", TestJson.Options, Ct))!.Items.ShouldBeEmpty();
        (await office.GetFromJsonAsync<List<CalendarLayerResponse>>("/api/v1/calendar/layers", TestJson.Options, Ct))![0].Hidden.ShouldBeTrue();
        (await StatusAsync(office, HttpMethod.Get, "/api/v1/calendar/overlay?from=2026-01-01&to=2026-12-31")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task WithoutInvitations_Default_ParticipantsAssigned_NoResponseStatus_ResponseRejected()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var settings = (await office.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        settings["settings"]!["calendar"]!["invitationsEnabled"]!.GetValue<bool>().ShouldBeFalse("Vorgabe: ohne Einladungen und Zusagen");
        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        using var worker = await LoginAsync("lukas");
        var firm = (await CalendarsAsync(office)).First(c => c.Name == "Firmenkalender");
        var id = Guid.CreateVersion7();
        var start = TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), ICalendarFormat.Berlin).Date.AddDays(3).AddHours(9);
        var created = await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm.Id, title = "Baubesprechung Ausbau", kind = "meeting", allDay = false, start, end = start.AddHours(1),
            participantUserIds = new[] { lukas.Id }, externalAttendees = Planner, sendInvitations = true,
        });
        created.Attendees.ShouldNotBeNull().ShouldHaveSingleItem().Name.ShouldNotBeNullOrEmpty();
        created.Notice.ShouldBeNull("Ohne Einladungen wird keine E-Mail verschickt.");

        var inbox = (await worker.GetFromJsonAsync<NotificationInbox>("/api/v1/notifications", TestJson.Options, Ct))!;
        inbox.Items.ShouldContain(n => n.Title == "Neuer Termin: Baubesprechung Ausbau");
        inbox.Items.ShouldNotContain(n => n.Title.StartsWith("Einladung", StringComparison.Ordinal));
        var day = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var seen = (await EventsAsync(worker, day, day)).Single(o => o.EventId == id);
        seen.MyResponse.ShouldBeNull();
        (await worker.GetFromJsonAsync<CalendarEventDetail>($"/api/v1/calendar/events/{id}", TestJson.Options, Ct))!.MyResponse.ShouldBeNull();
        (await StatusAsync(worker, HttpMethod.Post, $"/api/v1/calendar/events/{id}/response", new { response = "accepted" })).ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Invitation_NotifiesAttendee_ResponseNotifiesOrganizer_StaleVersionConflicts_Search()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        using (var admin = await _factory.CreateClientAsAsync("chef", StandardRoles.AdministratorId))
        {
            await SetInvitationsAsync(admin, true);
        }

        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        using var worker = await LoginAsync("lukas");
        var firm = (await CalendarsAsync(office)).First(c => c.Name == "Firmenkalender");
        var id = Guid.CreateVersion7();
        var start = TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), ICalendarFormat.Berlin).Date.AddDays(3).AddHours(9);
        var created = await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm.Id, title = "Baubesprechung Rohbau", kind = "meeting", allDay = false, start, end = start.AddHours(1),
            participantUserIds = new[] { lukas.Id }, externalAttendees = Planner, reminderMinutes = ThirtyFifteen,
            location = "Besprechungsraum",
        });
        created.ExternalAttendees.ShouldBe(["planer@example.com"]);
        created.ReminderMinutes.ShouldBe([15, 30]);
        created.Attendees.ShouldNotBeNull().ShouldHaveSingleItem().Response.ShouldBe(AttendeeResponse.NeedsAction);

        var inbox = (await worker.GetFromJsonAsync<NotificationInbox>("/api/v1/notifications", TestJson.Options, Ct))!;
        inbox.Items.ShouldContain(n => n.Title == "Einladung: Baubesprechung Rohbau" && n.Link!.Contains($"termin={id}"));
        var seen = (await EventsAsync(worker, start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).Single(o => o.EventId == id);
        seen.MyResponse.ShouldBe(AttendeeResponse.NeedsAction);

        var answered = await SendAsync<CalendarEventDetail>(worker, HttpMethod.Post, $"/api/v1/calendar/events/{id}/response", new { response = "declined", comment = "Bin auf der Baustelle" });
        answered.MyResponse.ShouldBe(AttendeeResponse.Declined);
        (await office.GetFromJsonAsync<NotificationInbox>("/api/v1/notifications", TestJson.Options, Ct))!.Items
            .ShouldContain(n => n.Title.EndsWith("hat abgesagt", StringComparison.Ordinal) && n.Body!.Contains("Baubesprechung Rohbau", StringComparison.Ordinal));
        (await StatusAsync(office, HttpMethod.Post, $"/api/v1/calendar/events/{id}/response", new { response = "accepted" })).ShouldBe(HttpStatusCode.NotFound);

        // Parallele Änderung: veraltete Version wird abgelehnt.
        var changed = await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm.Id, title = "Baubesprechung Rohbau (verlegt)", kind = "meeting", allDay = false, start = start.AddHours(1), end = start.AddHours(2),
            participantUserIds = new[] { lukas.Id }, expectedVersion = created.Version,
        });
        changed.Version.ShouldBeGreaterThan(created.Version);
        using var stale = await office.PutAsJsonAsync($"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm.Id, title = "Alter Stand", kind = "meeting", allDay = false, start, end = start.AddHours(1), expectedVersion = created.Version,
        }, Ct);
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await stale.Content.ReadAsStringAsync(Ct)).ShouldContain("VERSION_CONFLICT");
        (await worker.GetFromJsonAsync<NotificationInbox>("/api/v1/notifications", TestJson.Options, Ct))!.Items
            .ShouldContain(n => n.Title.StartsWith("Termin verschoben", StringComparison.Ordinal));

        var found = (await office.GetFromJsonAsync<List<CalendarOccurrence>>("/api/v1/calendar/search?q=verlegt", TestJson.Options, Ct))!;
        found.ShouldHaveSingleItem().EventId.ShouldBe(id);
        (await office.GetFromJsonAsync<List<CalendarOccurrence>>("/api/v1/calendar/search?q=Besprechungsraum", TestJson.Options, Ct))!.ShouldBeEmpty(
            "Der Ort wurde beim Verlegen entfernt.");

        (await StatusAsync(office, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = firm.Id, title = "Falsche Adresse", kind = "meeting", allDay = false, start, end = start.AddHours(1), externalAttendees = NoMail,
        })).ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    private const string GoogleExport = """
        BEGIN:VCALENDAR
        PRODID:-//Google Inc//Google Calendar 70.9054//EN
        VERSION:2.0
        X-WR-CALNAME:Termine Kunden
        X-WR-TIMEZONE:Europe/Berlin
        BEGIN:VEVENT
        DTSTART:20261104T080000Z
        DTEND:20261104T093000Z
        UID:abc123@google.com
        SUMMARY:Kundentermin Musterhaus
        LOCATION:Musterstraße 1\, 84028 Landshut
        DESCRIPTION:Aufmaß\nBitte Plan mitbringen
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;VALUE=DATE:20261109
        DTEND;VALUE=DATE:20261110
        RRULE:FREQ=WEEKLY;BYDAY=MO;COUNT=4
        EXDATE;VALUE=DATE:20261116
        UID:serie-1@google.com
        SUMMARY:Wochenplanung
        END:VEVENT
        END:VCALENDAR
        """;

    [Fact]
    public async Task IcsImport_PreviewThenImport_DuplicatesByUid_FeedServesIcsUntilRevoked()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var personal = (await CalendarsAsync(office)).Single(c => c.Kind == CalendarKind.Personal && c.Access == CalendarAccess.Manage);
        var content = GoogleExport.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);

        var preview = await SendAsync<CalendarImportPreview>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal.Id}/import/preview", new { content });
        preview.Name.ShouldBe("Termine Kunden");
        preview.New.ShouldBe(2);
        var first = preview.Items.Single(i => i.Uid == "abc123@google.com");
        first.Start.ShouldBe(new DateTime(2026, 11, 4, 9, 0, 0), "UTC in Ortszeit (Winterzeit).");
        preview.Items.Single(i => i.Uid == "serie-1@google.com").Recurrence.ShouldNotBeNullOrEmpty();

        var result = await SendAsync<CalendarImportResult>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal.Id}/import", new { content });
        result.Created.ShouldBe(2);
        var events = await EventsAsync(office, "2026-11-01", "2026-12-31");
        events.Where(e => e.Title == "Wochenplanung").Select(e => e.Start.Day).ShouldBe([9, 23, 30], "Serie ohne den ausgenommenen 16.11.");
        events.Single(e => e.Title == "Kundentermin Musterhaus").Location.ShouldBe("Musterstraße 1, 84028 Landshut");

        // Zweiter Import derselben Datei: keine Dubletten; geänderter Titel wird aktualisiert.
        var again = await SendAsync<CalendarImportPreview>(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal.Id}/import/preview",
            new { content = content.Replace("SUMMARY:Kundentermin Musterhaus", "SUMMARY:Kundentermin Musterhaus (bestätigt)", StringComparison.Ordinal) });
        again.New.ShouldBe(0);
        again.Update.ShouldBe(1);
        again.Unchanged.ShouldBe(1);
        (await StatusAsync(office, HttpMethod.Post, $"/api/v1/calendar/calendars/{personal.Id}/import/preview", new { content = "kein Kalender" }))
            .ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Abonnement: geheime Adresse, liefert iCalendar, nach Widerruf 404.
        var feed = await SendAsync<CalendarFeedResponse>(office, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarId = personal.Id });
        feed.Url.ShouldNotBeNull().ShouldContain("/api/v1/public/calendar-feeds/");
        var path = new Uri(feed.Url).AbsolutePath;
        using var anonymous = _factory.CreateClient();
        using var ics = await anonymous.GetAsync(new Uri(path, UriKind.Relative), Ct);
        ics.StatusCode.ShouldBe(HttpStatusCode.OK);
        ics.Content.Headers.ContentType!.MediaType.ShouldBe("text/calendar");
        var text = await ics.Content.ReadAsStringAsync(Ct);
        text.ShouldContain("UID:abc123@google.com");
        text.ShouldContain("RRULE:FREQ=WEEKLY");
        (await office.GetFromJsonAsync<List<CalendarFeedResponse>>("/api/v1/calendar/feeds", TestJson.Options, Ct))!.ShouldHaveSingleItem().Url.ShouldBeNull();

        var planning = await SendAsync<CalendarFeedResponse>(office, HttpMethod.Post, "/api/v1/calendar/feeds", new { layer = "planning" });
        using var planningIcs = await anonymous.GetAsync(new Uri(new Uri(planning.Url!).AbsolutePath, UriKind.Relative), Ct);
        (await planningIcs.Content.ReadAsStringAsync(Ct)).ShouldContain("BEGIN:VCALENDAR");

        (await StatusAsync(office, HttpMethod.Delete, $"/api/v1/calendar/feeds/{feed.Id}")).ShouldBe(HttpStatusCode.NoContent);
        using var revoked = await anonymous.GetAsync(new Uri(path, UriKind.Relative), Ct);
        revoked.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var guessed = await anonymous.GetAsync(new Uri("/api/v1/public/calendar-feeds/raten.ics", UriKind.Relative), Ct);
        guessed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Reminder_SentOnceToParticipants_NotToDeclined()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        using (var admin = await _factory.CreateClientAsAsync("chef", StandardRoles.AdministratorId))
        {
            await SetInvitationsAsync(admin, true);
        }

        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        var max = await _factory.CreateUserAsync("max", roleIds: StandardRoles.SiteWorkerId);
        using var worker = await LoginAsync("lukas");
        using var other = await LoginAsync("max");
        var firm = (await CalendarsAsync(office)).First(c => c.Name == "Firmenkalender");
        // Termine stehen in Ortszeit (Europe/Berlin).
        var start = TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), ICalendarFormat.Berlin).DateTime.AddMinutes(20);
        start = new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute, 0);
        var id = Guid.CreateVersion7();
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm.Id, title = "Lieferung Zement", kind = "delivery", allDay = false, start, end = start.AddHours(1),
            participantUserIds = new[] { lukas.Id, max.Id }, reminderMinutes = Thirty,
        });
        await SendAsync<CalendarEventDetail>(other, HttpMethod.Post, $"/api/v1/calendar/events/{id}/response", new { response = "declined" });

        var scopes = _factory.Services.GetRequiredService<IServiceScopeFactory>();
        (await CalendarReminderJob.RunOnceAsync(scopes, _factory.Clock, Ct)).ShouldBeGreaterThan(0);
        (await CalendarReminderJob.RunOnceAsync(scopes, _factory.Clock, Ct)).ShouldBe(0, "Jede Erinnerung nur einmal.");
        (await worker.GetFromJsonAsync<NotificationInbox>("/api/v1/notifications", TestJson.Options, Ct))!.Items
            .ShouldContain(n => n.Title == "Erinnerung: Lieferung Zement");
        (await other.GetFromJsonAsync<NotificationInbox>("/api/v1/notifications", TestJson.Options, Ct))!.Items
            .ShouldNotContain(n => n.Title == "Erinnerung: Lieferung Zement");
    }

    [Fact]
    public async Task SyncOperations_SaveRespondDelete_LikeRest()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        using (var admin = await _factory.CreateClientAsAsync("chef", StandardRoles.AdministratorId))
        {
            await SetInvitationsAsync(admin, true);
        }

        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        using var worker = await LoginAsync("lukas");
        var own = (await CalendarsAsync(worker)).Single(c => c.Kind == CalendarKind.Personal && c.Access == CalendarAccess.Manage);
        var firm = (await CalendarsAsync(worker)).First(c => c.Name == "Firmenkalender");
        var id = Guid.CreateVersion7();

        var saved = (await worker.PushAsync(SyncClient.Op("calendarEvent.save", id, new
        {
            calendarId = own.Id, title = "Werkzeug abholen", kind = "other", allDay = false, start = "2026-11-06T07:00:00", end = "2026-11-06T07:30:00",
            reminderMinutes = Ten,
        }))).Results.Single();
        saved.Status.ShouldBe(Modules.Sync.Exports.SyncOperationStatus.Applied, saved.Message);
        saved.Entity!["title"]!.GetValue<string>().ShouldBe("Werkzeug abholen");
        var version = saved.Version!.Value;

        var conflict = (await worker.PushAsync(SyncClient.Op("calendarEvent.save", id, new
        {
            calendarId = own.Id, title = "Alt", kind = "other", allDay = false, start = "2026-11-06T07:00:00", end = "2026-11-06T07:30:00", expectedVersion = version - 1,
        }))).Results.Single();
        conflict.Status.ShouldBe(Modules.Sync.Exports.SyncOperationStatus.Rejected);
        conflict.Code.ShouldBe("VERSION_CONFLICT");

        var foreign = (await worker.PushAsync(SyncClient.Op("calendarEvent.save", Guid.CreateVersion7(), new
        {
            calendarId = firm.Id, title = "Firmenfeier", kind = "meeting", allDay = true, start = "2026-11-06T00:00:00", end = "2026-11-07T00:00:00",
        }))).Results.Single();
        foreign.Status.ShouldBe(Modules.Sync.Exports.SyncOperationStatus.Rejected);
        foreign.Code.ShouldBe("PERMISSION_DENIED");

        var invite = Guid.CreateVersion7();
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{invite}", new
        {
            calendarId = (await CalendarsAsync(office)).First(c => c.Name == "Firmenkalender").Id, title = "Sicherheitsunterweisung", kind = "training", allDay = false,
            start = "2026-11-06T13:00:00", end = "2026-11-06T14:00:00", participantUserIds = new[] { lukas.Id },
        });
        var responded = (await worker.PushAsync(SyncClient.Op("calendarEvent.respond", invite, new { response = "accepted" }))).Results.Single();
        responded.Status.ShouldBe(Modules.Sync.Exports.SyncOperationStatus.Applied, responded.Message);
        responded.Entity!["myResponse"]!.GetValue<string>().ShouldBe("accepted");

        var deleted = (await worker.PushAsync(SyncClient.Op("calendarEvent.delete", id, new JsonObject()))).Results.Single();
        deleted.Status.ShouldBe(Modules.Sync.Exports.SyncOperationStatus.Applied);
        (await worker.PushAsync(SyncClient.Op("calendarEvent.delete", id, new JsonObject()))).Results.Single().Status
            .ShouldBe(Modules.Sync.Exports.SyncOperationStatus.Applied, "Schon gelöscht gilt als erledigt.");
        (await EventsAsync(worker, "2026-11-06", "2026-11-06")).Select(e => e.Title).ShouldBe(["Sicherheitsunterweisung"]);
    }
}
