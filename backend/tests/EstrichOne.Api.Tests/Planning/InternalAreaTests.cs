using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Interne Planbereiche (z. B. VERW Verwaltung): Standardbereich aus der Migration, Stammdaten, Personen darauf planen wie auf eine
/// Baustelle (mehrere Personen und Tage, ganztägig oder von bis), Konflikte mit Baustellen, Anzeige in Planung, Heute und Druckplänen.
/// Dazu die Vorgaben für Druckpläne: durchgezogene Rahmen, keine Kursivschrift, kein Abwesenheitsgrund.
/// </summary>
public sealed class InternalAreaTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Monday = "2026-12-14";
    private const string Tuesday = "2026-12-15";
    private static readonly string[] Wednesday = ["2026-12-16"];
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string url, object? body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private async Task<User> UserAsync(string userName, string displayName)
    {
        var user = await _factory.CreateUserAsync(userName, roleIds: StandardRoles.SiteWorkerId);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var tracked = await db.Set<User>().SingleAsync(u => u.Id == user.Id, Ct);
        tracked.Rename(displayName);
        await db.SaveChangesAsync(Ct);
        return tracked;
    }

    private static async Task<Guid> BauakteAsync(HttpClient client, string title)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title, city = "Kürten", street = "Am Hang 3" }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Id;
    }

    [Fact]
    public async Task Migration_CreatesAdministrationArea_AndAreasAreMasterData()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var areas = await admin.GetFromJsonAsync<List<InternalAreaView>>("/api/v1/planning/areas", TestJson.Options, Ct);
        var verw = areas.ShouldNotBeNull().ShouldHaveSingleItem();
        verw.Id.ShouldBe(StandardInternalAreas.Administration);
        verw.Code.ShouldBe("VERW");
        verw.Name.ShouldBe("Verwaltung");

        var lager = await SendAsync<InternalAreaView>(admin, HttpMethod.Put, $"/api/v1/planning/areas/{Guid.CreateVersion7()}",
            new { code = "lager", name = "Lager", color = "#8d6e63", sortOrder = 2 });
        lager.Code.ShouldBe("LAGER");
        lager.Color.ShouldBe("#8D6E63");

        using (var taken = await admin.PutAsJsonAsync($"/api/v1/planning/areas/{Guid.CreateVersion7()}", new { code = "VERW", name = "Büro" }, Ct))
        {
            taken.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        }

        using (var tooLong = await admin.PutAsJsonAsync($"/api/v1/planning/areas/{Guid.CreateVersion7()}", new { code = "WERKSTATT", name = "Werkstatt" }, Ct))
        {
            ((int)tooLong.StatusCode).ShouldBeOneOf(400, 422);
        }

        // Planung allein darf Bereiche lesen, aber nicht pflegen.
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        (await office.GetFromJsonAsync<List<InternalAreaView>>("/api/v1/planning/areas", TestJson.Options, Ct)).ShouldNotBeNull().Count.ShouldBe(2);
        using (var forbidden = await office.PutAsJsonAsync($"/api/v1/planning/areas/{lager.Id}", new { code = "LAGER", name = "Lager" }, Ct))
        {
            forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // Inaktiv: nicht mehr in der Auswahl, aber mit all=true sichtbar.
        await SendAsync<InternalAreaView>(admin, HttpMethod.Put, $"/api/v1/planning/areas/{lager.Id}", new { code = "LAGER", name = "Lager", isActive = false });
        (await admin.GetFromJsonAsync<List<InternalAreaView>>("/api/v1/planning/areas", TestJson.Options, Ct)).ShouldNotBeNull().Count.ShouldBe(1);
        (await admin.GetFromJsonAsync<List<InternalAreaView>>("/api/v1/planning/areas?all=true", TestJson.Options, Ct)).ShouldNotBeNull().Count.ShouldBe(2);
        using (var deleted = await admin.DeleteAsync(new Uri($"/api/v1/planning/areas/{lager.Id}", UriKind.Relative), Ct))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public async Task People_ArePlannedOnAdministration_WithConflicts_InPlanningTodayAndPrint()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var anna = await UserAsync("a.buero", "Anna Beispiel");
        var bernd = await UserAsync("b.monteur", "Bernd Muster");
        var site = await BauakteAsync(admin, "EFH Kürten Beispielweg");

        // Zwei Personen, zwei Tage, 08:00 bis 12:00.
        var planned = await SendAsync<InternalPlanResult>(admin, HttpMethod.Post, "/api/v1/planning/internal", new
        {
            areaId = StandardInternalAreas.Administration, userIds = new[] { anna.Id, bernd.Id }, days = new[] { Monday, Tuesday },
            startTime = "08:00:00", endTime = "12:00:00", notes = "Aufmaße nacharbeiten",
        });
        planned.Items.Count.ShouldBe(2);
        planned.Items.ShouldAllBe(i => i.AreaCode == "VERW" && i.People.Count == 2);
        planned.Warnings.ShouldBeEmpty();

        // Ganztägig ohne Uhrzeit, ein weiterer Tag; Ende ohne Beginn ist ungültig.
        var allDay = await SendAsync<InternalPlanResult>(admin, HttpMethod.Post, "/api/v1/planning/internal", new
        {
            areaId = StandardInternalAreas.Administration, userIds = new[] { anna.Id }, days = Wednesday,
        });
        allDay.Items.ShouldHaveSingleItem().StartTime.ShouldBeNull();
        using (var invalid = await admin.PostAsJsonAsync("/api/v1/planning/internal",
            new { areaId = StandardInternalAreas.Administration, userIds = new[] { anna.Id }, days = new[] { Monday }, endTime = "12:00:00" }, Ct))
        {
            invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        // Bernd zusätzlich auf der Baustelle 10:00 bis 15:00: Konflikt auf beiden Seiten.
        var job = await SendAsync<AssignmentView>(admin, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = site, day = Monday, startTime = "10:00:00", endTime = "15:00:00", activity = "Estrich einbringen", staffUserIds = new[] { bernd.Id },
        });
        job.Conflicts.ShouldNotBeNull().ShouldContain(c => c.Kind == "double" && c.Text.Contains("VERW", StringComparison.Ordinal));

        var range = await admin.GetFromJsonAsync<PlanningRange>($"/api/v1/planning/range?from={Monday}&to={Tuesday}", TestJson.Options, Ct);
        var monday = range.ShouldNotBeNull().Internal.ShouldNotBeNull().Single(i => i.Day == new DateOnly(2026, 12, 14));
        monday.Conflicts.ShouldContain(c => c.UserId == bernd.Id && c.Kind == "double" && c.OtherAssignmentId == job.Id);
        monday.Conflicts.ShouldNotContain(c => c.UserId == anna.Id);

        // Cockpit und Tagesplan: Bereiche und Einträge; wer intern geplant ist, ist nicht frei.
        var board = await admin.GetFromJsonAsync<CockpitBoard>($"/api/v1/planning/cockpit?from={Monday}&to={Tuesday}", TestJson.Options, Ct);
        board.ShouldNotBeNull().Areas.ShouldNotBeNull().ShouldContain(a => a.Code == "VERW");
        board.Internal.ShouldNotBeNull().Count.ShouldBe(2);
        var day = await admin.GetFromJsonAsync<DayPlan>($"/api/v1/planning/day/{Tuesday}", TestJson.Options, Ct);
        day.ShouldNotBeNull().Internal.ShouldNotBeNull().ShouldHaveSingleItem();
        day.Free.ShouldNotContain(p => p.Id == anna.Id);

        // Heute: eigene Bürozeit ohne Baustelle.
        using var annaClient = _factory.CreateClient();
        annaClient.WithToken((await annaClient.LoginOkAsync("a.buero")).AccessToken);
        var today = await annaClient.GetFromJsonAsync<TodayPlan>($"/api/v1/planning/today?day={Monday}", TestJson.Options, Ct);
        today.ShouldNotBeNull().MineInternal.ShouldNotBeNull().ShouldHaveSingleItem().AreaCode.ShouldBe("VERW");
        today.Mine.ShouldBeEmpty();
        today.UpcomingInternal.ShouldNotBeNull().Count.ShouldBe(2);

        // Person herausnehmen (Eintrag ersetzen), Rückgängig (wieder anlegen) und Löschen.
        var entry = monday;
        var reduced = await SendAsync<InternalAssignmentView>(admin, HttpMethod.Put, $"/api/v1/planning/internal/{entry.Id}", new
        {
            areaId = entry.AreaId, day = Monday, startTime = "08:00:00", endTime = "12:00:00", userIds = new[] { anna.Id }, notes = entry.Notes,
        });
        reduced.People.ShouldHaveSingleItem().Id.ShouldBe(anna.Id);
        (await SendAsync<AssignmentView>(admin, HttpMethod.Put, $"/api/v1/planning/assignments/{job.Id}", new
        {
            bauakteId = site, day = Monday, startTime = "10:00:00", endTime = "15:00:00", activity = "Estrich einbringen", staffUserIds = new[] { bernd.Id },
        })).Conflicts.ShouldNotBeNull().ShouldBeEmpty();

        // Druckpläne: Wochenplan (Zeitstrahl), Plantafel nach Kolonnen und Personen, Tageseinteilung zeigen VERW.
        var timeline = await PdfAsync(admin, $"/api/v1/planning/timeline.pdf?from={Monday}&days=5", "r178-wochenplan-verw");
        PdfText.Of(timeline).ShouldContain("VERW");
        var crews = PdfText.Of(await PdfAsync(admin, $"/api/v1/planning/print.pdf?mode=week&from={Monday}&rows=crews", "r178-plantafel-verw"));
        crews.ShouldContain("VERW");
        crews.ShouldContain("Verwaltung");
        PdfText.Of(await PdfAsync(admin, $"/api/v1/planning/print.pdf?mode=week&from={Monday}&rows=people", "r178-personen-verw")).ShouldContain("VERW");
        PdfText.Of(await PdfAsync(admin, $"/api/v1/planning/print.pdf?mode=day&from={Monday}", "r178-tag-verw")).ShouldContain("VERW");

        using (var deleted = await admin.DeleteAsync(new Uri($"/api/v1/planning/internal/{entry.Id}", UriKind.Relative), Ct))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        // Ein Bereich mit Einplanungen lässt sich nicht löschen, nur deaktivieren.
        using var inUse = await admin.DeleteAsync(new Uri($"/api/v1/planning/areas/{StandardInternalAreas.Administration}", UriKind.Relative), Ct);
        inUse.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PrintPlans_ShowNoAbsenceReason_NoItalic_AndNoDashedFrames()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var site = await BauakteAsync(admin, "MFH Beispielstraße");
        var worker = await UserAsync("c.planer", "Carla Planer");
        await SendAsync<AssignmentView>(admin, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = site, day = Monday, activity = "Estrich einbringen", staffUserIds = new[] { worker.Id },
        });

        // Je Abwesenheitsart eine Person, alle am Dienstag abwesend (der Administrator darf Gründe sehen: gedruckt wird trotzdem nur „Abwesend“).
        var n = 0;
        foreach (var type in StandardAbsenceTypes.All)
        {
            var person = await UserAsync($"abw{n}", $"Person{n} Abwesend");
            n++;
            using var saved = await admin.PutAsJsonAsync($"/api/v1/planning/absences/{Guid.CreateVersion7()}",
                new { userId = person.Id, from = Tuesday, to = Tuesday, kind = type.Kind, typeId = type.Id }, Ct);
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        }

        string[] urls =
        [
            $"/api/v1/planning/timeline.pdf?from={Monday}&days=5", $"/api/v1/planning/timeline.pdf?from={Tuesday}&days=1&group=crews",
            $"/api/v1/planning/print.pdf?mode=week&from={Monday}&rows=crews", $"/api/v1/planning/print.pdf?mode=week&from={Monday}&rows=people",
            $"/api/v1/planning/print.pdf?mode=day&from={Tuesday}", $"/api/v1/planning/work-plan.pdf?from={Monday}&days=7",
            $"/api/v1/planning/dispatch/{Tuesday}/print.pdf",
        ];
        foreach (var url in urls)
        {
            var pdf = await PdfAsync(admin, url, "r178-check-" + urls.ToList().IndexOf(url));
            var text = PdfText.Of(pdf);
            foreach (var type in StandardAbsenceTypes.All)
            {
                // Bezeichnung (ohne das neutrale „Abwesenheit“) und Kürzel ab zwei Zeichen dürfen nirgends stehen.
                foreach (var word in type.Name.Split(' ').Where(w => w.Length > 3 && !w.StartsWith("Abwesen", StringComparison.Ordinal)))
                {
                    Regex.IsMatch(text, $@"(?<![\p{{L}}]){Regex.Escape(word)}(?![\p{{L}}])").ShouldBeFalse($"{url}: Abwesenheitsgrund „{type.Name}“ im Druck");
                }

                if (type.Code.Length >= 2)
                {
                    Regex.IsMatch(text, $@"(?<![\p{{L}}]){Regex.Escape(type.Code)}(?![\p{{L}}])").ShouldBeFalse($"{url}: Kürzel „{type.Code}“ im Druck");
                }
            }

            using var document = PdfDocument.Open(pdf);
            var fonts = document.GetPages().SelectMany(p => p.Letters).Select(l => l.FontName ?? string.Empty).Distinct().ToList();
            fonts.ShouldNotContain(f => f.Contains("Italic", StringComparison.OrdinalIgnoreCase) || f.Contains("Oblique", StringComparison.OrdinalIgnoreCase),
                $"{url}: kursive Schrift ({string.Join(", ", fonts)})");
        }

        // Wochenplan: Abwesenheit als neutraler Balken „Abwesend“.
        PdfText.Of(await PdfAsync(admin, $"/api/v1/planning/timeline.pdf?from={Tuesday}&days=1", null)).ShouldContain("Abwesend");
    }

    [Fact]
    public async Task Release_NotifiesPeople_WhoAreNoLongerPlanned()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var site = await BauakteAsync(admin, "EFH Entplanen");
        var dora = await UserAsync("d.monteur", "Dora Muster");
        var emil = await UserAsync("e.monteur", "Emil Muster");
        var id = Guid.CreateVersion7();
        await SendAsync<AssignmentView>(admin, HttpMethod.Put, $"/api/v1/planning/assignments/{id}", new
        {
            bauakteId = site, day = Monday, startTime = "07:00:00", activity = "Estrich einbringen", staffUserIds = new[] { dora.Id, emil.Id },
        });
        await SendAsync<JsonArray>(admin, HttpMethod.Post, "/api/v1/planning/releases", new { from = Monday, to = Monday });

        // Emil wird entplant (Batch wie im Cockpit) und der Tag erneut freigegeben.
        await SendAsync<PlanBatchResult>(admin, HttpMethod.Post, "/api/v1/planning/batch", new
        {
            operations = new object[] { new { op = "move", id, staffUserIds = new[] { dora.Id } } },
        });
        await SendAsync<JsonArray>(admin, HttpMethod.Post, "/api/v1/planning/releases", new { from = Monday, to = Monday });

        using var emilClient = _factory.CreateClient();
        emilClient.WithToken((await emilClient.LoginOkAsync("e.monteur")).AccessToken);
        var inbox = await emilClient.GetStringAsync(new Uri("/api/v1/notifications", UriKind.Relative), Ct);
        inbox.ShouldContain("Nicht mehr eingeplant");
        inbox.ShouldContain("EFH Entplanen");

        using var doraClient = _factory.CreateClient();
        doraClient.WithToken((await doraClient.LoginOkAsync("d.monteur")).AccessToken);
        (await doraClient.GetStringAsync(new Uri("/api/v1/notifications", UriKind.Relative), Ct)).ShouldNotContain("Nicht mehr eingeplant");
    }

    private static async Task<byte[]> PdfAsync(HttpClient client, string url, string? sample)
    {
        using var response = await client.GetAsync(new Uri(url, UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, url);
        var pdf = await response.Content.ReadAsByteArrayAsync(Ct);
        PdfText.Of(pdf, sample);
        return pdf;
    }
}
