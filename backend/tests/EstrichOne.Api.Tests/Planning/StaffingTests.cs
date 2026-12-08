using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Infrastructure.Persistence.Migrations;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Kolonnen ohne feste Personen: Tagesbesetzung im Einsatz, Stammbesetzung nur als Vorschlag, Migration bestehender Einsätze,
/// „Meine Einsätze“ und „Heute“ aus der Tagesbesetzung, Konflikte (doppelt eingeteilt, abwesend), Übernahme vom Vortag.
/// </summary>
public sealed class StaffingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Day = "2026-11-04";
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

    private static async Task<Guid> BauakteAsync(HttpClient client, string title)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title, city = "Musterstadt", street = "Am Hang 3" }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Id;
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

    private async Task<HttpClient> WorkerAsync(string userName)
    {
        var client = _factory.CreateClient();
        client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
        return client;
    }

    /// <summary>SQL der Migration unverändert ausführen (ohne Platzhalter-Auswertung wie bei ExecuteSqlRaw).</summary>
    private static async Task MigrateAsync(EstrichOneDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(Ct);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = TagesbesetzungImEinsatz.MaterializeSql;
        await command.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task Migration_WritesFormerCrewStaffingIntoAssignments_WithoutLosingAnyone()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await UserAsync("lukas", "Lukas Berger");
        var anna = await UserAsync("anna", "Anna Kraus");
        var tom = await UserAsync("tom", "Tom Weber");
        var eva = await UserAsync("eva", "Eva Lang");
        var nord = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{nord}", new { name = "Kolonne Nord", leaderUserId = lukas.Id, memberUserIds = new[] { anna.Id, tom.Id } });
        var halle = await BauakteAsync(office, "Halle Nord");
        var efh = await BauakteAsync(office, "EFH Beispiel");
        var first = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = halle, day = Day, activity = "Estrich einbringen", crewId = nord,
        });
        var second = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = efh, day = "2026-11-05", activity = "Randdämmung", crewId = nord,
        });

        // Stand vor der Umstellung nachstellen: Besetzung kam aus der Kolonne, im Einsatz nur Zusatzpersonen und Ausnahmen.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            await db.Set<Assignment>().Where(a => a.Id == first.Id).ExecuteUpdateAsync(s => s
                .SetProperty(a => a.UserIds, new List<Guid> { eva.Id }).SetProperty(a => a.ExcludedUserIds, new List<Guid> { tom.Id }), Ct);
            await db.Set<Assignment>().Where(a => a.Id == second.Id).ExecuteUpdateAsync(s => s
                .SetProperty(a => a.UserIds, new List<Guid>()).SetProperty(a => a.ExcludedUserIds, new List<Guid>()), Ct);
            // Am 05.11. galt eine eigene Tagesbesetzung der Kolonne.
            db.Add(CrewDay.Create(nord, new DateOnly(2026, 11, 5), [tom.Id, eva.Id], []));
            await db.SaveChangesAsync(Ct);

            await MigrateAsync(db);
            var migrated = await db.Set<Assignment>().AsNoTracking().Where(a => a.CrewId == nord).ToDictionaryAsync(a => a.Id, Ct);
            migrated[first.Id].UserIds.ShouldBe([lukas.Id, anna.Id, eva.Id], ignoreOrder: true);
            migrated[first.Id].ExcludedUserIds.ShouldBeEmpty();
            migrated[second.Id].UserIds.ShouldBe([tom.Id, eva.Id], ignoreOrder: true);
        }

        // Die Stammbesetzung bleibt als Vorschlag erhalten.
        var crews = await office.GetFromJsonAsync<List<CrewResponse>>("/api/v1/planning/crews", TestJson.Options, Ct);
        crews!.Single(c => c.Id == nord).MemberUserIds.ShouldBe([anna.Id, tom.Id, lukas.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task MyAssignments_FollowDailyStaffing_NotCrewMembership_AndTodayShowsMineNextAndOverview()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await UserAsync("lukas", "Lukas Berger");
        var anna = await UserAsync("anna", "Anna Kraus");
        var tom = await UserAsync("tom", "Tom Weber");
        var nord = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{nord}", new { name = "Sprinter 1", memberUserIds = new[] { anna.Id } });
        var halle = await BauakteAsync(office, "Halle Nord");
        var efh = await BauakteAsync(office, "EFH Beispiel");

        // Kolonne ohne Personen ist eine Planungszeile: erlaubt, aber mit Hinweis.
        var empty = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = efh, day = Day, startTime = "13:00:00", activity = "Aufmaß", crewId = nord, staffUserIds = Array.Empty<Guid>(),
        });
        empty.People.ShouldBeEmpty();
        empty.Warnings.ShouldContain("Noch niemand eingeteilt.");

        // Tagesbesetzung ausdrücklich: Lukas und Tom, Anna (Stammbesetzung) ist heute nicht dabei.
        var job = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = halle, day = Day, startTime = "07:00:00", endTime = "12:00:00", activity = "Estrich einbringen EG", crewId = nord,
            staffUserIds = new[] { lukas.Id, tom.Id },
        });
        job.People.Select(p => p.Name).ShouldBe(["Lukas Berger", "Tom Weber"]);
        await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = efh, day = "2026-11-06", startTime = "08:00:00", activity = "Belegreifmessung", userIds = new[] { lukas.Id },
        });

        using var annaClient = await WorkerAsync("anna");
        (await annaClient.GetFromJsonAsync<PlanningRange>($"/api/v1/planning/mine?from={Day}&to={Day}", TestJson.Options, Ct))!.Assignments.ShouldBeEmpty();
        using var lukasClient = await WorkerAsync("lukas");
        var mine = await lukasClient.GetFromJsonAsync<PlanningRange>($"/api/v1/planning/mine?from={Day}&to={Day}", TestJson.Options, Ct);
        mine!.Assignments.ShouldHaveSingleItem().Id.ShouldBe(job.Id);

        // Heute für Lukas: sein Einsatz mit Kollegen, Adresse, Navigation; danach der nächste Einsatz; keine Tagesübersicht.
        var today = await lukasClient.GetFromJsonAsync<TodayPlan>($"/api/v1/planning/today?day={Day}", TestJson.Options, Ct);
        var item = today!.Mine.ShouldHaveSingleItem();
        item.Title.ShouldBe("Halle Nord");
        item.Address.ShouldBe("Am Hang 3, Musterstadt");
        item.NavigationUrl.ShouldNotBeNull().ShouldContain("openstreetmap.org");
        item.People.Select(p => p.Name).ShouldBe(["Lukas Berger", "Tom Weber"]);
        item.CrewName.ShouldBe("Sprinter 1");
        item.IsMine.ShouldBeTrue();
        today.Upcoming.ShouldHaveSingleItem().Activity.ShouldBe("Belegreifmessung");
        today.Overview.ShouldBeNull();
        today.CanPlan.ShouldBeFalse();

        // Lukas sieht die Bauakte über die Tagesbesetzung.
        using (var visible = await lukasClient.GetAsync(new Uri($"/api/v1/bauakten/{halle}", UriKind.Relative), Ct))
        {
            visible.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Planung: Tagesübersicht aller Einsätze mit Besetzung, unbesetzte und freie Personen.
        var plan = await office.GetFromJsonAsync<TodayPlan>($"/api/v1/planning/today?day={Day}", TestJson.Options, Ct);
        plan!.CanPlan.ShouldBeTrue();
        var overview = plan.Overview.ShouldNotBeNull();
        overview.Assignments.Select(a => a.Title).ShouldBe(["Halle Nord", "EFH Beispiel"]);
        overview.Unstaffed.ShouldBe(1);
        overview.Free.Select(p => p.Id).ShouldContain(anna.Id);
        overview.Free.Select(p => p.Id).ShouldNotContain(lukas.Id);

        using var invalid = await office.GetAsync(new Uri("/api/v1/planning/today?day=gestern", UriKind.Relative), Ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Conflicts_DoubleOnSameDay_AbsenceFromHr_ButCrewTourIsNoConflict_AndOlderClientsGetSuggestion()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await UserAsync("lukas", "Lukas Berger");
        var anna = await UserAsync("anna", "Anna Kraus");
        var nord = Guid.CreateVersion7();
        var sued = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{nord}", new { name = "Kolonne Nord", memberUserIds = new[] { lukas.Id, anna.Id } });
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{sued}", new { name = "Kolonne Süd", memberUserIds = Array.Empty<Guid>() });
        await SendAsync<AbsenceView>(office, HttpMethod.Put, $"/api/v1/planning/absences/{Guid.CreateVersion7()}", new { userId = anna.Id, from = Day, to = Day, kind = "sick" });
        var halle = await BauakteAsync(office, "Halle Nord");
        var efh = await BauakteAsync(office, "EFH Beispiel");
        var garage = await BauakteAsync(office, "Garage Beispiel");

        // Älterer Client ohne staffUserIds: Vorschlag aus der Stammbesetzung.
        var first = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = halle, day = Day, activity = "Estrich einbringen", crewId = nord,
        });
        first.People.Select(p => p.Id).ShouldBe([lukas.Id, anna.Id], ignoreOrder: true);
        var absence = first.Conflicts.ShouldNotBeNull().ShouldHaveSingleItem();
        absence.Kind.ShouldBe("absence");
        absence.UserId.ShouldBe(anna.Id);
        absence.Text.ShouldBe("Anna Kraus ist abwesend.", "In der Planung heißt Krankheit nur „abwesend“.");

        // Zweite Baustelle derselben Kolonne am Tag (Tour): kein Doppelt-Konflikt; Vorschlag aus dem ersten Einsatz.
        var tour = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = efh, day = Day, activity = "Randdämmung", crewId = nord,
        });
        tour.People.Select(p => p.Id).ShouldBe([lukas.Id, anna.Id], ignoreOrder: true);
        tour.Conflicts.ShouldNotBeNull().ShouldNotContain(c => c.Kind == "double");

        // Lukas zusätzlich bei Kolonne Süd: doppelt eingeteilt.
        var twice = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = garage, day = Day, activity = "Estrich einbringen", crewId = sued, staffUserIds = new[] { lukas.Id },
        });
        var conflict = twice.Conflicts.ShouldNotBeNull().ShouldHaveSingleItem();
        conflict.Kind.ShouldBe("double");
        conflict.UserId.ShouldBe(lukas.Id);
        conflict.OtherAssignmentId.ShouldNotBeNull();
        twice.Warnings.ShouldContain("Lukas Berger ist an diesem Tag mehrfach eingeplant.");

        // Person per Ziehen einteilen (Batch, Probelauf): Konflikt sofort sichtbar, nichts gespeichert.
        var dry = await SendAsync<PlanBatchResult>(office, HttpMethod.Post, "/api/v1/planning/batch", new
        {
            dryRun = true, operations = new object[] { new { op = "move", id = twice.Id, staffUserIds = new[] { lukas.Id, anna.Id } } },
        });
        dry.Warnings.ShouldContain("Anna Kraus ist abwesend.");
        (await office.GetFromJsonAsync<PlanningRange>($"/api/v1/planning/range?from={Day}&to={Day}", TestJson.Options, Ct))!
            .Assignments.Single(a => a.Id == twice.Id).People.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task CopyFromPreviousDay_FillsEmptyAssignmentsAndRosters_KeepsStaffedOnesUnlessOverwrite()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var lukas = await UserAsync("lukas", "Lukas Berger");
        var anna = await UserAsync("anna", "Anna Kraus");
        var tom = await UserAsync("tom", "Tom Weber");
        var nord = Guid.CreateVersion7();
        var sued = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{nord}", new { name = "Kolonne Nord" });
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{sued}", new { name = "Kolonne Süd", sortOrder = 1 });
        var halle = await BauakteAsync(office, "Halle Nord");
        var efh = await BauakteAsync(office, "EFH Beispiel");

        // Montag: Nord mit Lukas und Anna auf der Halle, Süd ohne Einsatz mit Tom vorbesetzt.
        await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = halle, day = "2026-11-02", activity = "Estrich einbringen", crewId = nord, staffUserIds = new[] { lukas.Id, anna.Id },
        });
        await SendAsync<CockpitCell>(office, HttpMethod.Put, $"/api/v1/planning/crews/{sued}/days/2026-11-02/roster", new { memberUserIds = new[] { tom.Id } });

        // Dienstag: Nord hat einen unbesetzten Einsatz, Süd noch keinen.
        var tuesday = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = halle, day = "2026-11-03", activity = "Estrich einbringen OG", crewId = nord, staffUserIds = Array.Empty<Guid>(),
        });

        var copied = await SendAsync<StaffingCopyResult>(office, HttpMethod.Post, "/api/v1/planning/staffing/copy", new
        {
            sourceFrom = "2026-11-02", targetFrom = "2026-11-03", days = 1,
        });
        copied.Assignments.ShouldBe(1);
        copied.Rosters.ShouldBe(1);
        var board = await office.GetFromJsonAsync<CockpitBoard>("/api/v1/planning/cockpit?from=2026-11-03&to=2026-11-03", TestJson.Options, Ct);
        board!.Assignments.Single(a => a.Id == tuesday.Id).People.Select(p => p.Name).ShouldBe(["Anna Kraus", "Lukas Berger"]);
        board.Crews.Single(c => c.Id == sued).Cells.Single().Members.Select(m => m.Name).ShouldBe(["Tom Weber"]);

        // Neuer Einsatz für Süd am Dienstag übernimmt die Vorbesetzung des Tages.
        var sued2 = await SendAsync<AssignmentView>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = efh, day = "2026-11-03", activity = "Randdämmung", crewId = sued,
        });
        sued2.People.ShouldHaveSingleItem().Id.ShouldBe(tom.Id);

        // Ohne Überschreiben bleibt eine geänderte Besetzung; mit Überschreiben wird sie ersetzt.
        await SendAsync<PlanBatchResult>(office, HttpMethod.Post, "/api/v1/planning/batch", new
        {
            operations = new object[] { new { op = "move", id = tuesday.Id, staffUserIds = new[] { lukas.Id } } },
        });
        (await SendAsync<StaffingCopyResult>(office, HttpMethod.Post, "/api/v1/planning/staffing/copy", new
        {
            sourceFrom = "2026-11-02", targetFrom = "2026-11-03",
        })).Skipped.ShouldBe(2);
        (await SendAsync<StaffingCopyResult>(office, HttpMethod.Post, "/api/v1/planning/staffing/copy", new
        {
            sourceFrom = "2026-11-02", targetFrom = "2026-11-03", overwrite = true,
        })).Assignments.ShouldBe(2);

        using var invalid = await office.PostAsJsonAsync("/api/v1/planning/staffing/copy", new { sourceFrom = "2026-11-02", targetFrom = "2026-11-02" }, Ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var worker = await WorkerAsync("tom");
        using var forbidden = await worker.PostAsJsonAsync("/api/v1/planning/staffing/copy", new { sourceFrom = "2026-11-02", targetFrom = "2026-11-03" }, Ct);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
