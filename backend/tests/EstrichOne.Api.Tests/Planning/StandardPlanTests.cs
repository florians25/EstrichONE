using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Standard-Arbeitsplan: wiederkehrende interne Einplanung („montags und mittwochs 09:00 bis 15:00 Uhr in VERW“). Die Einträge entstehen beim
/// Lesen; Abwesenheit, Feiertag, Baustelle und eigene Einplanung gehen vor, Entplanen legt eine Ausnahme an, „Regel beenden“ setzt das Ende.
/// Dazu die Standard-Tagesarbeitszeit der Einstellungen (Vorgabe 06:30 bis 15:00 Uhr).
/// </summary>
public sealed class StandardPlanTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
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

    private static async Task SendAsync(HttpClient client, HttpMethod method, string url, object? body, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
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

    private static async Task<List<InternalAssignmentView>> InternalAsync(HttpClient client, DateOnly from, DateOnly to) =>
        (await client.GetFromJsonAsync<PlanningRange>($"/api/v1/planning/range?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", TestJson.Options, Ct))
            .ShouldNotBeNull().Internal.ShouldNotBeNull().ToList();

    [Fact]
    public void Expand_OnlyRuleDays_AndPrecedence()
    {
        var user = Guid.CreateVersion7();
        var rule = StandardPlanRule.Create(Guid.CreateVersion7(), user);
        rule.Update(StandardInternalAreas.Administration, 1 | 4, new TimeOnly(9, 0), new TimeOnly(15, 0), Monday, null, null);
        var none = new StandardPlan.DayFacts(false, false, []);
        var entries = StandardPlan.Expand([rule], [], Monday, Monday.AddDays(13), new HashSet<DateOnly>(), (_, _) => none);
        entries.Select(e => e.Entry.Day).ShouldBe([Monday, Monday.AddDays(2), Monday.AddDays(7), Monday.AddDays(9)]);
        entries.ShouldAllBe(e => e.RuleId == rule.Id && e.Entry.UserIds.Single() == user && e.Entry.StartTime == new TimeOnly(9, 0));
        StandardPlan.Resolve(entries[1].Entry.Id, [rule]).ShouldBe((rule, Monday.AddDays(2)));
        StandardPlan.Resolve(Guid.CreateVersion7(), [rule]).ShouldBeNull();

        // Feiertag, Ausnahme, Abwesenheit, Baustelle und eigene Einplanung zur selben Zeit unterdrücken den Eintrag.
        StandardPlan.Expand([rule], [], Monday, Monday, new HashSet<DateOnly> { Monday }, (_, _) => none).ShouldBeEmpty();
        StandardPlan.Expand([rule], [StandardPlanSkip.Create(rule.Id, Monday)], Monday, Monday, new HashSet<DateOnly>(), (_, _) => none).ShouldBeEmpty();
        StandardPlan.Expand([rule], [], Monday, Monday, new HashSet<DateOnly>(), (_, _) => none with { Absent = true }).ShouldBeEmpty();
        StandardPlan.Expand([rule], [], Monday, Monday, new HashSet<DateOnly>(), (_, _) => none with { OnSite = true }).ShouldBeEmpty();
        StandardPlan.Expand([rule], [], Monday, Monday, new HashSet<DateOnly>(),
            (_, _) => none with { Internal = [(new TimeOnly(14, 0), new TimeOnly(16, 0))] }).ShouldBeEmpty();
        StandardPlan.Expand([rule], [], Monday, Monday, new HashSet<DateOnly>(),
            (_, _) => none with { Internal = [(new TimeOnly(15, 0), new TimeOnly(17, 0))] }).ShouldHaveSingleItem();

        // Gültigkeit und „Regel beenden“.
        rule.EndBefore(Monday.AddDays(7));
        StandardPlan.Expand([rule], [], Monday, Monday.AddDays(13), new HashSet<DateOnly>(), (_, _) => none).Count.ShouldBe(2);
        rule.EndBefore(Monday);
        rule.IsEmpty.ShouldBeTrue();
        Should.Throw<ArgumentException>(() => rule.Update(StandardInternalAreas.Administration, 0, null, null, null, null, null));
        Should.Throw<ArgumentException>(() => rule.Update(StandardInternalAreas.Administration, 1, new TimeOnly(15, 0), new TimeOnly(9, 0), null, null, null));
    }

    [Fact]
    public async Task Rule_AppearsWithoutPlanning_AbsenceAndSiteWin_SkipAndEnd()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var anna = await UserAsync("a.buero", "Anna Büro");
        var ruleId = Guid.CreateVersion7();
        var rule = await SendAsync<StandardPlanRuleView>(admin, HttpMethod.Put, $"/api/v1/planning/standard/{ruleId}", new
        {
            userId = anna.Id, areaId = StandardInternalAreas.Administration, weekdays = 1 | 4, startTime = "09:00:00", endTime = "15:00:00",
        });
        rule.Summary.ShouldBe("Mo, Mi 09:00 bis 15:00 Uhr, VERW");
        rule.UserName.ShouldBe("Anna Büro");
        (await admin.GetFromJsonAsync<List<StandardPlanRuleView>>($"/api/v1/planning/standard?userId={anna.Id}", TestJson.Options, Ct))
            .ShouldNotBeNull().ShouldHaveSingleItem().Id.ShouldBe(ruleId);

        // Ohne Planen: Montag und Mittwoch in der Planung, im Cockpit und unter „Heute“.
        var week = await InternalAsync(admin, Monday, Monday.AddDays(6));
        week.Select(i => i.Day).ShouldBe([Monday, Monday.AddDays(2)]);
        week.ShouldAllBe(i => i.StandardRuleId == ruleId && i.AreaCode == "VERW" && i.People.Single().Id == anna.Id);
        var board = await admin.GetFromJsonAsync<CockpitBoard>($"/api/v1/planning/cockpit?from={Monday:yyyy-MM-dd}&to={Monday.AddDays(4):yyyy-MM-dd}",
            TestJson.Options, Ct);
        board.ShouldNotBeNull().Internal.ShouldNotBeNull().Count.ShouldBe(2);
        using var annaClient = _factory.CreateClient();
        annaClient.WithToken((await annaClient.LoginOkAsync("a.buero")).AccessToken);
        (await annaClient.GetFromJsonAsync<TodayPlan>($"/api/v1/planning/today?day={Monday:yyyy-MM-dd}", TestJson.Options, Ct))
            .ShouldNotBeNull().MineInternal.ShouldNotBeNull().ShouldHaveSingleItem().StandardRuleId.ShouldBe(ruleId);
        var day = await admin.GetFromJsonAsync<DayPlan>($"/api/v1/planning/day/{Monday:yyyy-MM-dd}", TestJson.Options, Ct);
        day.ShouldNotBeNull().Free.ShouldNotContain(p => p.Id == anna.Id);

        // Abwesenheit geht vor: Urlaub am Mittwoch unterdrückt den Standardeintrag.
        await SendAsync<AbsenceView>(admin, HttpMethod.Put, $"/api/v1/planning/absences/{Guid.CreateVersion7()}", new
        {
            userId = anna.Id, from = Monday.AddDays(2), to = Monday.AddDays(2), kind = "vacation",
        });
        (await InternalAsync(admin, Monday, Monday.AddDays(6))).Select(i => i.Day).ShouldBe([Monday]);

        // Baustelle am Montag: der Tag gilt als Ausnahme, kein Konflikt.
        using var site = await admin.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "Halle Nord", city = "Kürten" }, Ct);
        var bauakte = (await site.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Id;
        var job = await SendAsync<AssignmentView>(admin, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = bauakte, day = Monday, startTime = "07:00:00", endTime = "12:00:00", activity = "Estrich einbringen", staffUserIds = new[] { anna.Id },
        });
        job.Conflicts.ShouldNotBeNull().ShouldBeEmpty();
        (await InternalAsync(admin, Monday, Monday.AddDays(6))).ShouldBeEmpty();
        await SendAsync(admin, HttpMethod.Delete, $"/api/v1/planning/assignments/{job.Id}", null, HttpStatusCode.NoContent);

        // Nächste Woche: Entplanen nur dieses Tages (DELETE wie in den Apps) legt eine Ausnahme an, Rückgängig entfernt sie.
        var next = Monday.AddDays(7);
        var entry = (await InternalAsync(admin, next, next)).ShouldHaveSingleItem();
        await SendAsync(admin, HttpMethod.Delete, $"/api/v1/planning/internal/{entry.Id}", null, HttpStatusCode.NoContent);
        (await InternalAsync(admin, next, next)).ShouldBeEmpty();
        await SendAsync(admin, HttpMethod.Delete, $"/api/v1/planning/standard/{ruleId}/skip/{next:yyyy-MM-dd}", null, HttpStatusCode.NoContent);
        (await InternalAsync(admin, next, next)).ShouldHaveSingleItem().Id.ShouldBe(entry.Id);
        await SendAsync(admin, HttpMethod.Post, $"/api/v1/planning/standard/{ruleId}/skip", new { day = next }, HttpStatusCode.NoContent);
        (await InternalAsync(admin, next, next)).ShouldBeEmpty();

        // Ändern eines Standardeintrags (andere Uhrzeit) speichert einen eigenen Eintrag für den Tag.
        var wednesday = next.AddDays(2);
        var standard = (await InternalAsync(admin, wednesday, wednesday)).ShouldHaveSingleItem();
        var changed = await SendAsync<InternalAssignmentView>(admin, HttpMethod.Put, $"/api/v1/planning/internal/{standard.Id}", new
        {
            areaId = StandardInternalAreas.Administration, day = wednesday, startTime = "10:00:00", endTime = "12:00:00", userIds = new[] { anna.Id },
        });
        changed.StandardRuleId.ShouldBeNull();
        (await InternalAsync(admin, wednesday, wednesday)).ShouldHaveSingleItem().StartTime.ShouldBe(new TimeOnly(10, 0));

        // Regel ab einem Tag beenden: danach keine Einträge mehr, der Bereich lässt sich nicht löschen.
        var ended = await SendAsync<StandardPlanRuleView>(admin, HttpMethod.Post, $"/api/v1/planning/standard/{ruleId}/end", new { day = Monday.AddDays(14) });
        ended.ValidTo.ShouldBe(Monday.AddDays(13));
        (await InternalAsync(admin, Monday.AddDays(14), Monday.AddDays(27))).ShouldBeEmpty();
        await SendAsync(admin, HttpMethod.Delete, $"/api/v1/planning/areas/{StandardInternalAreas.Administration}", null, HttpStatusCode.Conflict);

        // Pflegen nur mit Planungsrecht.
        using var worker = await _factory.CreateClientAsAsync("bau", StandardRoles.SiteWorkerId);
        await SendAsync(worker, HttpMethod.Put, $"/api/v1/planning/standard/{Guid.CreateVersion7()}", new
        {
            userId = anna.Id, areaId = StandardInternalAreas.Administration, weekdays = 2,
        }, HttpStatusCode.Forbidden);
        await SendAsync(admin, HttpMethod.Delete, $"/api/v1/planning/standard/{ruleId}", null, HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task StandardWorkday_DefaultsTo0630To1500_AndIsUsedWhenPlanningWithoutTime()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var current = (await admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        var planning = current["settings"]!["planning"]!;
        planning["dayStart"]!.GetValue<string>().ShouldBe("06:30:00");
        planning["dayEnd"]!.GetValue<string>().ShouldBe("15:00:00");
        planning["breakRule"]!.GetValue<string>().ShouldBe("law");

        var anna = await UserAsync("a.bau", "Anna Bau");
        using var site = await admin.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "Halle Süd", city = "Kürten" }, Ct);
        var bauakte = (await site.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Id;
        var board = await SendAsync<DispatchBoard>(admin, HttpMethod.Post, $"/api/v1/planning/dispatch/{Monday:yyyy-MM-dd}/moves",
            new { target = "person", id = anna.Id, toBauakteId = bauakte });
        var job = board.Sites.ShouldHaveSingleItem().Jobs.ShouldHaveSingleItem();
        job.StartTime.ShouldBe(new TimeOnly(6, 30));
        job.EndTime.ShouldBe(new TimeOnly(15, 0));

        // Eigene Zeit des Betriebs (Ende vor Beginn wird auf die Vorgabe zurückgesetzt).
        var settings = current["settings"]!.AsObject();
        settings["planning"] = new JsonObject { ["dayStart"] = "07:15:00", ["dayEnd"] = "16:00:00" };
        using (var saved = await admin.PutAsJsonAsync("/api/v1/settings",
            new JsonObject { ["settings"] = settings.DeepClone(), ["version"] = current["version"]!.DeepClone() }, Ct))
        {
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        }

        var reread = (await admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!["settings"]!["planning"]!;
        reread["dayStart"]!.GetValue<string>().ShouldBe("07:15:00");
        reread["dayEnd"]!.GetValue<string>().ShouldBe("16:00:00");
        new Modules.Organization.Exports.PlanningSettings { DayStart = new(16, 0), DayEnd = new(8, 0) }.Normalize().DayStart.ShouldBe(new TimeOnly(6, 30));
    }
}
