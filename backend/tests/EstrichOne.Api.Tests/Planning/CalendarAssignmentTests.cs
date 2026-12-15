using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Einsatz im Kalender planen: Der Kalender legt einen echten Einsatz der Baustellenplanung an (kein Kalendertermin),
/// der sofort in der Ebene Baustellenplanung, in der Planung der Bauakte und im Wochenplan steht. Verschieben im Kalender
/// ändert den Einsatz. Farben je Bauakte (Vorgabe), je Kolonne oder einheitlich; Rechte wie in der Planung.
/// Feste Uhr: Montag der übernächsten Woche, 8:00 Uhr Europe/Berlin, damit der Test zu jeder Tages- und Jahreszeit gleich läuft.
/// </summary>
public sealed class CalendarAssignmentTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private DateOnly _monday;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), ICalendarFormat.Berlin).DateTime);
        _monday = today.AddDays(14 - ((int)today.DayOfWeek + 6) % 7);
        var eight = _monday.ToDateTime(new TimeOnly(8, 0));
        _factory.Clock.SetUtcNow(new DateTimeOffset(eight, ICalendarFormat.Berlin.GetUtcOffset(eight)).ToUniversalTime());
    }

    /// <summary>Tag der Testwoche (0 = Montag) als JJJJ-MM-TT.</summary>
    private string Day(int offset) => _monday.AddDays(offset).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private DateTime At(int offset, int hour, int minute = 0) => _monday.AddDays(offset).ToDateTime(new TimeOnly(hour, minute));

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

    private async Task<CalendarOverlayResponse> OverlayAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<CalendarOverlayResponse>($"/api/v1/calendar/overlay?from={Day(0)}&to={Day(6)}", TestJson.Options, Ct))!;

    private async Task<HttpClient> LoginAsync(string userName)
    {
        var client = _factory.CreateClient();
        return client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
    }

    private static async Task<Guid> BauakteAsync(HttpClient client, string title)
    {
        using var created = await client.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title, city = "Landshut", street = "Werkstraße 1" }, Ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Id;
    }

    [Fact]
    public async Task AssignmentFromCalendar_IsRealAssignment_InOverlayBauakteAndWeek_MoveChangesIt()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        var anna = await _factory.CreateUserAsync("anna", roleIds: StandardRoles.SiteWorkerId);
        using var worker = await LoginAsync("lukas");
        var bauakte = await BauakteAsync(office, "Wohnanlage Süd");
        var hub = _factory.Services.GetRequiredService<CalendarHub>();
        var (connection, changes) = hub.Subscribe(lukas.Id);

        // Kalender: „Einsatz (Baustelle)“ mit Bauakte, Tag, Zeit, Personen und Tätigkeit.
        var id = Guid.CreateVersion7();
        var saved = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{id}", new
        {
            bauakteId = bauakte, kind = "screed", day = Day(2), startTime = "07:00:00", endTime = "15:30:00", activity = "Estrich einbringen EG",
            crewId = (Guid?)null, userIds = Array.Empty<Guid>(), staffUserIds = new[] { lukas.Id, anna.Id }, resourceIds = Array.Empty<Guid>(), notes = "Pumpe ab 6:30",
        });
        saved.People.Select(p => p.Id).ShouldBe([lukas.Id, anna.Id], ignoreOrder: true);
        changes.TryRead(out var change).ShouldBeTrue("Offene Kalender laden nach dem Speichern neu.");
        change!.Type.ShouldBe("planning");

        // Ebene Baustellenplanung: derselbe Einsatz, mit Farbe der Bauakte, für die Planung verschiebbar.
        var layers = (await office.GetFromJsonAsync<List<CalendarLayerResponse>>("/api/v1/calendar/layers", TestJson.Options, Ct))!;
        layers[0].ColorBy.ShouldBe("bauakte");
        layers[0].CanPlan.ShouldBeTrue();
        var item = (await OverlayAsync(office)).Items.ShouldHaveSingleItem();
        item.Id.ShouldBe(id);
        item.BauakteId.ShouldBe(bauakte);
        item.Start.ShouldBe(At(2, 7));
        item.End.ShouldBe(At(2, 15, 30));
        item.StartTime.ShouldBe(new TimeOnly(7, 0));
        item.EndTime.ShouldBe(new TimeOnly(15, 30));
        item.Color.ShouldBe(CalendarPalette.For(bauakte));
        item.Editable.ShouldBeTrue();
        item.Notes.ShouldBe("Pumpe ab 6:30");

        // Eingeteilte sehen ihn als eigenen Einsatz, dürfen ihn aber nicht ändern (Rechte wie in der Planung).
        (await worker.GetFromJsonAsync<List<CalendarLayerResponse>>("/api/v1/calendar/layers", TestJson.Options, Ct))![0].CanPlan.ShouldBeFalse();
        var own = (await OverlayAsync(worker)).Items.ShouldHaveSingleItem();
        own.Mine.ShouldBeTrue();
        own.Editable.ShouldBeFalse();
        (await StatusAsync(worker, HttpMethod.Post, $"/api/v1/planning/assignments/{id}/move", new { day = Day(3), startTime = "08:00:00" }))
            .ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(worker, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = bauakte, day = Day(2), activity = "Nacharbeiten", staffUserIds = new[] { lukas.Id },
        })).ShouldBe(HttpStatusCode.Forbidden);

        // Bauakte und Wochenplan lesen dieselben Einsätze.
        var week = (await office.GetFromJsonAsync<PlanningRange>($"/api/v1/planning/range?from={Day(0)}&to={Day(6)}", TestJson.Options, Ct))!;
        week.Assignments.ShouldHaveSingleItem().Id.ShouldBe(id);
        week.Assignments[0].BauakteId.ShouldBe(bauakte);
        (await worker.GetFromJsonAsync<PlanningRange>($"/api/v1/planning/mine?from={Day(0)}&to={Day(6)}", TestJson.Options, Ct))!
            .Assignments.ShouldHaveSingleItem().Activity.ShouldBe("Estrich einbringen EG");

        // Verschieben im Kalender: Tag und Zeit des Einsatzes ändern sich, Besetzung bleibt.
        var moved = await SendAsync<AssignmentView>(office, HttpMethod.Post, $"/api/v1/planning/assignments/{id}/move", new
        {
            day = Day(3), startTime = "09:00:00", endTime = "13:00:00",
        });
        moved.Day.ShouldBe(_monday.AddDays(3));
        moved.People.Count.ShouldBe(2);
        changes.TryRead(out change).ShouldBeTrue();
        var after = (await OverlayAsync(office)).Items.ShouldHaveSingleItem();
        after.Day.ShouldBe(_monday.AddDays(3));
        after.Start.ShouldBe(At(3, 9));
        after.End.ShouldBe(At(3, 13));

        // Ganztägig verschoben (ohne Uhrzeit): steht oben als Tageseintrag.
        await SendAsync<AssignmentView>(office, HttpMethod.Post, $"/api/v1/planning/assignments/{id}/move", new { day = Day(4) });
        var allDay = (await OverlayAsync(office)).Items.ShouldHaveSingleItem();
        allDay.AllDay.ShouldBeTrue();
        allDay.StartTime.ShouldBeNull();

        // Löschen meldet sich ebenfalls bei offenen Kalendern.
        (await StatusAsync(office, HttpMethod.Delete, $"/api/v1/planning/assignments/{id}")).ShouldBe(HttpStatusCode.NoContent);
        while (changes.TryRead(out change))
        {
            change!.Type.ShouldBe("planning");
        }

        (await OverlayAsync(office)).Items.ShouldBeEmpty();
        hub.Unsubscribe(lukas.Id, connection);
    }

    [Fact]
    public async Task AssignmentColors_ByBauakteCrewOrLayer_Validated()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        var first = await BauakteAsync(office, "Halle Nord");
        var second = await BauakteAsync(office, "Schule Ost");
        var crew = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{crew}", new { name = "Kolonne Nord", color = "#00838F" });
        foreach (var (bauakte, crewId) in new[] { (first, (Guid?)crew), (second, (Guid?)null) })
        {
            await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
            {
                bauakteId = bauakte, day = Day(1), startTime = "07:00:00", activity = "Estrich einbringen", crewId, staffUserIds = new[] { lukas.Id },
            });
        }

        // Vorgabe: je Bauakte eine feste Farbe aus der Palette.
        var items = (await OverlayAsync(office)).Items;
        items.Single(i => i.BauakteId == first).Color.ShouldBe(CalendarPalette.For(first));
        items.Single(i => i.BauakteId == second).Color.ShouldBe(CalendarPalette.For(second));
        CalendarPalette.Colors.Count.ShouldBe(12);
        CalendarPalette.Colors.Select(c => c.Color).ShouldContain(CalendarPalette.For(first));

        // Nach Kolonne: Kolonnenfarbe, ohne Kolonne die Farbe der Ebene.
        (await StatusAsync(office, HttpMethod.Put, "/api/v1/calendar/preferences/layer:planning", new { colorBy = "crew" })).ShouldBe(HttpStatusCode.NoContent);
        items = (await OverlayAsync(office)).Items;
        items.Single(i => i.BauakteId == first).Color.ShouldBe("#00838F");
        items.Single(i => i.BauakteId == second).Color.ShouldBe(CalendarEndpoints.PlanningColor);

        // Einheitlich: eigene Farbe der Ebene für alle Einsätze.
        (await StatusAsync(office, HttpMethod.Put, "/api/v1/calendar/preferences/layer:planning", new { colorBy = "layer", color = "#E76500" }))
            .ShouldBe(HttpStatusCode.NoContent);
        (await OverlayAsync(office)).Items.ShouldAllBe(i => i.Color == "#E76500");
        (await office.GetFromJsonAsync<List<CalendarLayerResponse>>("/api/v1/calendar/layers", TestJson.Options, Ct))![0].ColorBy.ShouldBe("layer");

        // Ungültig: unbekannte Farbwahl oder Farbwahl für Abwesenheiten.
        (await StatusAsync(office, HttpMethod.Put, "/api/v1/calendar/preferences/layer:planning", new { colorBy = "regenbogen" }))
            .ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await StatusAsync(office, HttpMethod.Put, "/api/v1/calendar/preferences/layer:absences", new { colorBy = "crew" }))
            .ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Die Farbwahl gilt je Benutzer.
        using var other = await _factory.CreateClientAsAsync("planer", StandardRoles.OfficeId);
        (await OverlayAsync(other)).Items.Single(i => i.BauakteId == first).Color.ShouldBe(CalendarPalette.For(first));
    }

    [Fact]
    public void Palette_EveryColorReadableWithWhiteOrDarkText()
    {
        static double Luminance(string hex)
        {
            var value = Convert.ToInt32(hex[1..], 16);
            static double Channel(int c)
            {
                var v = c / 255.0;
                return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel((value >> 16) & 0xFF) + 0.7152 * Channel((value >> 8) & 0xFF) + 0.0722 * Channel(value & 0xFF);
        }

        static double Ratio(string a, string b)
        {
            var (x, y) = (Luminance(a), Luminance(b));
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        foreach (var (color, name) in CalendarPalette.Colors)
        {
            Math.Max(Ratio(color, "#FFFFFF"), Ratio(color, "#1D1D1F")).ShouldBeGreaterThanOrEqualTo(4.5, name);
        }

        CalendarPalette.Colors.Select(c => c.Color).Distinct().Count().ShouldBe(12);
    }
}
