using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Notifications;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Stabilität des Kalenders: Serien teilen und verschieben ohne leere Restserien, Ende der Wiederholung zusammen mit dem Beginn
/// ändern, Benachrichtigungen der Betroffenen (Kolonnen, einzelne Vorkommen, keine erneute Einladung), Abonnement mit korrektem
/// ersten Termin, Erinnerungen genau einmal bei gleichzeitiger Prüfung.
/// </summary>
public sealed class CalendarStabilityTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DayOfWeek[] MondayFriday = [DayOfWeek.Monday, DayOfWeek.Friday];
    private static readonly int[] Fifteen = [15];

    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static Task<List<CalendarOccurrence>> EventsAsync(HttpClient client, string from, string to) =>
        client.GetFromJsonAsync<List<CalendarOccurrence>>($"/api/v1/calendar/events?from={from}&to={to}", TestJson.Options, Ct)!;

    private static async Task<Guid> FirmAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<CalendarResponse>>("/api/v1/calendar/calendars", TestJson.Options, Ct))!.First(c => c.Name == "Firmenkalender").Id;

    private async Task<HttpClient> LoginAsync(string userName)
    {
        var client = _factory.CreateClient();
        return client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
    }

    private static async Task<List<NotificationResponse>> InboxAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<NotificationInbox>("/api/v1/notifications", TestJson.Options, Ct))!.Items.ToList();

    [Fact]
    public async Task Series_StartAfterOldUntil_TogetherWithNewUntil_IsAccepted()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var firm = await FirmAsync(office);
        var id = Guid.CreateVersion7();
        var series = await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm, title = "Lagerrunde", kind = "meeting", allDay = false, start = "2027-01-04T07:00:00", end = "2027-01-04T07:30:00",
            recurrence = new { frequency = "weekly", until = "2027-01-31" },
        });

        // Beginn hinter das bisherige Ende der Wiederholung verlegen und das Ende gleichzeitig verlängern.
        var moved = await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm, title = "Lagerrunde", kind = "meeting", allDay = false, start = "2027-02-08T07:00:00", end = "2027-02-08T07:30:00",
            recurrence = new { frequency = "weekly", until = "2027-03-31" }, expectedVersion = series.Version,
        });
        moved.Recurrence.Until.ShouldBe(new DateOnly(2027, 3, 31));
        (await EventsAsync(office, "2027-02-01", "2027-03-31")).Count.ShouldBe(8);

        // Ohne neues Ende bleibt es ein Fehler (422 statt 500).
        using var invalid = await office.PutAsJsonAsync($"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm, title = "Lagerrunde", kind = "meeting", allDay = false, start = "2027-05-03T07:00:00", end = "2027-05-03T07:30:00",
            recurrence = new { frequency = "weekly", until = "2027-03-31" },
        }, Ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Following_FromFirstOccurrence_ReplacesSeries_InsteadOfLeavingEmptySeries()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var firm = await FirmAsync(office);
        // Beginn an einem Mittwoch, Wiederholung montags und freitags: das erste Vorkommen ist Freitag, 08.01.
        var id = Guid.CreateVersion7();
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm, title = "Materialrunde", kind = "meeting", allDay = false, start = "2027-01-06T09:00:00", end = "2027-01-06T09:30:00",
            recurrence = new { frequency = "weekly", weekdays = MondayFriday, count = 6 },
        });
        (await EventsAsync(office, "2027-01-01", "2027-01-31")).First().Start.ShouldBe(new DateTime(2027, 1, 8, 9, 0, 0));

        // „Dieses und alle folgenden“ am ersten Vorkommen bearbeiten: die alte Serie verschwindet ganz.
        var replacement = Guid.CreateVersion7();
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{replacement}", new
        {
            calendarId = firm, title = "Materialrunde neu", kind = "meeting", allDay = false, start = "2027-01-08T10:00:00", end = "2027-01-08T10:30:00",
            recurrence = new { frequency = "weekly", weekdays = MondayFriday, count = 6 }, seriesId = id, occurrenceDate = "2027-01-08", scope = "following",
        });
        using var gone = await office.GetAsync(new Uri($"/api/v1/calendar/events/{id}", UriKind.Relative), Ct);
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var events = await EventsAsync(office, "2027-01-01", "2027-01-31");
        events.ShouldAllBe(o => o.Title == "Materialrunde neu");
        events.Count.ShouldBe(6);

        // Löschen ab dem ersten Vorkommen entfernt die Serie ebenfalls ganz.
        using var deleted = await office.DeleteAsync(new Uri($"/api/v1/calendar/events/{replacement}?occurrence=2027-01-08&scope=following", UriKind.Relative), Ct);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using var scope = _factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<CalendarEvent>().CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task MovingWholeSeries_ShiftsSkippedDays_AndFollowingAtFirstMovesSeries()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var firm = await FirmAsync(office);
        var id = Guid.CreateVersion7();
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm, title = "Tagesbesprechung", kind = "meeting", allDay = false, start = "2027-01-04T07:00:00", end = "2027-01-04T07:15:00",
            recurrence = new { frequency = "daily", count = 5 },
        });
        using (var skip = await office.DeleteAsync(new Uri($"/api/v1/calendar/events/{id}?occurrence=2027-01-06&scope=occurrence", UriKind.Relative), Ct))
        {
            skip.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        // Ganze Serie einen Tag später: der ausgelassene Mittwoch wird zum ausgelassenen Donnerstag.
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Post, $"/api/v1/calendar/events/{id}/move", new
        {
            start = "2027-01-05T07:00:00", end = "2027-01-05T07:15:00", allDay = false, occurrenceDate = "2027-01-04", scope = "series",
        });
        (await EventsAsync(office, "2027-01-01", "2027-01-31")).Select(o => o.Start.Day).ShouldBe([5, 6, 8, 9]);

        // „Alle folgenden“ am ersten Vorkommen verschiebt die ganze Serie (keine leere Restserie, kein zweiter Termin).
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Post, $"/api/v1/calendar/events/{id}/move", new
        {
            start = "2027-01-05T08:00:00", end = "2027-01-05T08:15:00", allDay = false, occurrenceDate = "2027-01-05", scope = "following",
        });
        var after = await EventsAsync(office, "2027-01-01", "2027-01-31");
        after.ShouldAllBe(o => o.EventId == id && o.Start.Hour == 8);
        after.Select(o => o.Start.Day).ShouldBe([5, 6, 8, 9]);
    }

    [Fact]
    public async Task Notifications_ReachCrewMembers_SingleOccurrenceEditNoNewInvitation_DeletedOccurrenceAnnounced()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        var max = await _factory.CreateUserAsync("max", roleIds: StandardRoles.SiteWorkerId);
        using var participant = await LoginAsync("lukas");
        using var crewMember = await LoginAsync("max");
        var crewId = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{crewId}", new { name = "Kolonne Süd", memberUserIds = new[] { max.Id } });
        var firm = await FirmAsync(office);
        var id = Guid.CreateVersion7();
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{id}", new
        {
            calendarId = firm, title = "Wochenplanung", kind = "meeting", allDay = false, start = "2027-01-04T06:30:00", end = "2027-01-04T07:00:00",
            participantUserIds = new[] { lukas.Id }, crewIds = new[] { crewId }, recurrence = new { frequency = "weekly", count = 4 },
        });
        (await InboxAsync(crewMember)).ShouldContain(n => n.Title == "Neuer Termin: Wochenplanung", "Kolonnenmitglieder sind Betroffene (Standard ohne Einladungen).");
        (await InboxAsync(office)).ShouldBeEmpty("Wer ändert, erhält selbst keine Nachricht.");

        // Nur ein Vorkommen umbenennen: keine erneute Einladung, sondern „geändert“.
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = firm, title = "Wochenplanung mit Bauleitung", kind = "meeting", allDay = false, start = "2027-01-11T06:30:00",
            end = "2027-01-11T07:00:00", participantUserIds = new[] { lukas.Id }, crewIds = new[] { crewId }, seriesId = id, occurrenceDate = "2027-01-11",
            scope = "occurrence",
        });
        var inbox = await InboxAsync(participant);
        inbox.Count(n => n.Title.StartsWith("Neuer Termin:", StringComparison.Ordinal)).ShouldBe(1);
        inbox.ShouldContain(n => n.Title == "Termin geändert: Wochenplanung mit Bauleitung");

        // Ein Vorkommen löschen: die Betroffenen erfahren den Tag; der Link führt nicht ins Leere.
        using var deleted = await office.DeleteAsync(new Uri($"/api/v1/calendar/events/{id}?occurrence=2027-01-18&scope=occurrence", UriKind.Relative), Ct);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cancelled = (await InboxAsync(crewMember)).Single(n => n.Title == "Abgesagt: Wochenplanung");
        cancelled.Body.ShouldNotBeNull().ShouldContain("18.01.2027");
    }

    [Fact]
    public async Task Feed_WeeklySeries_StartsAtFirstRealOccurrence_AndSkipsEmptySeries()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var firm = await FirmAsync(office);
        var start = DateTime.Today.AddDays(7);
        while (start.DayOfWeek != DayOfWeek.Wednesday)
        {
            start = start.AddDays(1);
        }

        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = firm, title = "Montag und Freitag", kind = "meeting", allDay = false, start = start.AddHours(9), end = start.AddHours(10),
            recurrence = new { frequency = "weekly", weekdays = MondayFriday, count = 4 },
        });
        var feed = await SendAsync<CalendarFeedResponse>(office, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarIds = new[] { firm } });
        using var anonymous = _factory.CreateClient();
        var text = await anonymous.GetStringAsync(new Uri(new Uri(feed.Url!).PathAndQuery, UriKind.Relative), Ct);
        var friday = start.AddDays(2);
        text.ShouldContain($"DTSTART;TZID=Europe/Berlin:{friday:yyyyMMdd}T090000", Case.Sensitive,
            "Nach RFC 5545 zählt DTSTART als Termin: dort muss das erste echte Vorkommen stehen.");
        text.ShouldContain("RRULE:FREQ=WEEKLY;BYDAY=MO,FR;COUNT=4");
    }

    [Fact]
    public async Task Reminder_ParallelChecks_SendExactlyOnce()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        using var worker = await LoginAsync("lukas");
        var firm = await FirmAsync(office);
        var local = TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), ICalendarFormat.Berlin).DateTime.AddMinutes(10);
        var start = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0);
        await SendAsync<CalendarEventDetail>(office, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}", new
        {
            calendarId = firm, title = "Abnahme Kellerdecke", kind = "siteVisit", allDay = false, start, end = start.AddHours(1),
            participantUserIds = new[] { lukas.Id }, reminderMinutes = Fifteen,
        });

        var scopes = _factory.Services.GetRequiredService<IServiceScopeFactory>();
        var runs = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CalendarReminderJob.RunOnceAsync(scopes, _factory.Clock, Ct)));
        runs.Sum().ShouldBe(1);
        (await InboxAsync(worker)).Count(n => n.Title == "Erinnerung: Abnahme Kellerdecke").ShouldBe(1);
    }
}

/// <summary>
/// Zustellung der Pushnachrichten: Wiederholung bei vorübergehenden Fehlern (429, 5xx), Entfernen abgelaufener Abos,
/// Sammelnachricht bei vielen Hinweisen derselben Art.
/// </summary>
public sealed class PushDeliveryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly StubPushHandler _push = new();
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres, configureServices: services =>
        services.AddHttpClient(PushGateway.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _push));

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private sealed class StubPushHandler : HttpMessageHandler
    {
        public Queue<HttpStatusCode> Responses { get; } = new();

        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var status = Responses.Count > 0 ? Responses.Dequeue() : HttpStatusCode.Created;
            var response = new HttpResponseMessage(status);
            if (status == HttpStatusCode.TooManyRequests)
            {
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
            }

            return Task.FromResult(response);
        }
    }

    /// <summary>Versand bis nichts mehr wartet; die Uhr läuft mit, damit Wartezeiten zwischen Versuchen vergehen.</summary>
    private async Task DispatchAsync()
    {
        var dispatcher = _factory.Services.GetServices<IHostedService>().OfType<NotificationDispatcher>().Single();
        var run = Task.Run(async () =>
        {
            while (await dispatcher.DispatchBatchAsync(Ct) > 0)
            {
            }
        }, Ct);
        while (!run.IsCompleted)
        {
            _factory.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(20, Ct);
        }

        await run;
    }

    private async Task<(HttpClient Client, Guid Id)> WithBrowserAsync(string userName)
    {
        var user = await _factory.CreateUserAsync(userName, roleIds: StandardRoles.SiteWorkerId);
        var client = _factory.CreateClient();
        client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var point = key.ExportParameters(false).Q;
        var p256dh = PushCrypto.Base64Url([4, .. point.X!, .. point.Y!]);
        using var device = await client.PostAsJsonAsync("/api/v1/notifications/devices", new
        {
            platform = "web", token = $"https://fcm.googleapis.com/fcm/send/{userName}", p256dh, auth = PushCrypto.Base64Url(RandomNumberGenerator.GetBytes(16)),
        }, Ct);
        device.StatusCode.ShouldBe(HttpStatusCode.OK, await device.Content.ReadAsStringAsync(Ct));
        return (client, user.Id);
    }

    private async Task NotifyAsync(Guid userId, string title, NotificationCategory category = NotificationCategory.Calendar)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<INotifier>()
            .NotifyAsync([userId], new NotificationRequest(category, title), Ct);
    }

    private async Task<List<Notification>> RowsAsync(Guid userId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<Notification>().AsNoTracking()
            .Where(n => n.UserId == userId).ToListAsync(Ct);
    }

    [Fact]
    public async Task TransientErrors_AreRetried_PermanentErrorsAreNot_GoneRemovesDevice()
    {
        var (client, userId) = await WithBrowserAsync("lukas");

        _push.Responses.Enqueue(HttpStatusCode.ServiceUnavailable);
        _push.Responses.Enqueue(HttpStatusCode.TooManyRequests);
        await NotifyAsync(userId, "Termin verschoben: Abnahme");
        await DispatchAsync();
        _push.Calls.ShouldBe(3, "Zwei vorübergehende Fehler, dann zugestellt.");
        (await RowsAsync(userId)).Single().PushState.ShouldBe(PushState.Sent);

        _push.Responses.Enqueue(HttpStatusCode.BadRequest);
        await NotifyAsync(userId, "Erinnerung: Lieferung");
        await DispatchAsync();
        _push.Calls.ShouldBe(4, "Dauerhafte Fehler werden nicht wiederholt.");
        (await RowsAsync(userId)).Single(n => n.Title == "Erinnerung: Lieferung").PushState.ShouldBe(PushState.Failed);

        _push.Responses.Enqueue(HttpStatusCode.Gone);
        await NotifyAsync(userId, "Abgesagt: Baubesprechung");
        await DispatchAsync();
        (await client.GetFromJsonAsync<List<PushDeviceResponse>>("/api/v1/notifications/devices", TestJson.Options, Ct))!.ShouldBeEmpty(
            "Abgelaufene Abos werden entfernt.");
    }

    [Fact]
    public async Task ManyCalendarChanges_GoAsOneBundledPush()
    {
        var (_, userId) = await WithBrowserAsync("max");
        for (var i = 1; i <= 6; i++)
        {
            await NotifyAsync(userId, $"Einladung: Termin {i}");
        }

        await NotifyAsync(userId, "Neue Nachricht", NotificationCategory.Chat);
        await DispatchAsync();
        _push.Calls.ShouldBe(2, "Eine Sammelnachricht für den Kalender, der Chat einzeln.");
        (await RowsAsync(userId)).ShouldAllBe(n => n.PushState == PushState.Sent);
    }
}
