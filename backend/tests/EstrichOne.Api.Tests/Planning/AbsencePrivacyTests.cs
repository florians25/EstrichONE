using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Infrastructure.Persistence.Migrations;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Datenschutz bei Abwesenheiten: Art, Grund und Bemerkung fremder Abwesenheiten sieht nur, wer „Abwesenheitsgründe sehen“ hat
/// (Krankheit zusätzlich nur mit „Personal verwalten“). Alle anderen erhalten in jeder Antwort (Planung, Cockpit, Heute, Kalender,
/// Teamkalender, Personal, Disposition, Ausdrucke, Kalenderabo) nur eine neutrale Abwesenheit „Abwesend“. Die eigene sieht jeder.
/// Alle Namen und Daten sind erfunden.
/// </summary>
public sealed class AbsencePrivacyTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string SecretNote = "Hochzeit im Allgäu";

    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).DateTime);

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static async Task<string> TextAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, url + ": " + await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private static async Task<string> PdfAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, url);
        return PdfText.Flow(await response.Content.ReadAsByteArrayAsync(Ct));
    }

    private async Task<User> UserAsync(string userName, string displayName, params Guid[] roles)
    {
        var user = await _factory.CreateUserAsync(userName, roleIds: roles.Length == 0 ? [StandardRoles.SiteWorkerId] : roles);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var tracked = await db.Set<User>().SingleAsync(u => u.Id == user.Id, Ct);
        tracked.Rename(displayName);
        await db.SaveChangesAsync(Ct);
        return tracked;
    }

    private async Task<Guid> RoleAsync(string name, params string[] permissions)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var role = Role.Create(Guid.CreateVersion7(), name, "", isSystem: false, permissions);
        db.Add(role);
        await db.SaveChangesAsync(Ct);
        return role.Id;
    }

    private async Task<HttpClient> LoginAsync(string userName)
    {
        var client = _factory.CreateClient();
        client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
        return client;
    }

    /// <summary>Kein Hinweis auf die Art von Lukas (Sonderurlaub) und Max (Krankheit) im Text einer Antwort.</summary>
    private static void ShouldNotRevealReasons(string text, string where)
    {
        text.ShouldNotContain(SecretNote, Case.Insensitive, where);
        text.ShouldNotContain("Sonderurlaub", Case.Insensitive, where);
        text.ShouldNotContain("specialLeave", Case.Insensitive, where);
        text.ShouldNotContain("Krank", Case.Insensitive, where);
        text.ShouldNotContain("\"sick\"", Case.Insensitive, where);
        text.ShouldNotContain(StandardAbsenceTypes.SpecialLeave.ToString(), Case.Insensitive, where);
        text.ShouldNotContain(StandardAbsenceTypes.Sick.ToString(), Case.Insensitive, where);
    }

    [Fact]
    public async Task Reasons_OnlyForAuthorized_OwnAlwaysVisible_EverywhereOnTheServer()
    {
        using var admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
        // Büro ohne „Abwesenheitsgründe sehen“ (Planung, Personal sehen, Kalender) und Personalbüro mit dem Recht, aber ohne „Personal verwalten“.
        await UserAsync("buero", "Berta Büro", StandardRoles.OfficeId);
        var reasonsRole = await RoleAsync("Personalbüro", Permissions.PlanningRead, Permissions.HrRead, Permissions.CalendarRead, Permissions.AbsenceRequest,
            Permissions.AbsenceReasons);
        await UserAsync("personal", "Paula Personal", reasonsRole);
        var lukas = await UserAsync("lukas", "Lukas Lindner");
        var max = await UserAsync("max", "Max Mittermeier");
        using var office = await LoginAsync("buero");
        using var personnel = await LoginAsync("personal");
        using var lukasClient = await LoginAsync("lukas");
        using var maxClient = await LoginAsync("max");

        var crew = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(admin, HttpMethod.Put, $"/api/v1/planning/crews/{crew}", new { name = "Kolonne West", leaderUserId = lukas.Id, memberUserIds = new[] { max.Id } });
        var lukasEmployee = await SendAsync<EmployeeDetail>(admin, HttpMethod.Put, $"/api/v1/staff/employees/{Guid.CreateVersion7()}", new
        {
            firstName = "Lukas", lastName = "Lindner", userId = lukas.Id, vacationDaysPerYear = 28m,
        });
        await SendAsync<EmployeeDetail>(admin, HttpMethod.Put, $"/api/v1/staff/employees/{Guid.CreateVersion7()}", new
        {
            firstName = "Max", lastName = "Mittermeier", userId = max.Id, vacationDaysPerYear = 28m,
        });

        var today = Today;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var lukasAbsence = Guid.CreateVersion7();
        await SendAsync<AbsenceView>(admin, HttpMethod.Put, $"/api/v1/planning/absences/{lukasAbsence}", new
        {
            userId = lukas.Id, from = monday, to = monday.AddDays(6), kind = "specialLeave", typeId = StandardAbsenceTypes.SpecialLeave, note = SecretNote,
        });
        await SendAsync<SickNoteView>(admin, HttpMethod.Put, $"/api/v1/hr/sick-notes/{Guid.CreateVersion7()}", new
        {
            userId = max.Id, from = monday, to = monday.AddDays(6), note = "Grippe",
        });

        // Einsatz der Kolonne in der Woche (Konflikthinweise nennen keine Art) und für das Kalenderabo von Lukas.
        using (var created = await admin.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "Halle West", city = "Landshut", street = "Am Hang 3" }, Ct))
        {
            created.EnsureSuccessStatusCode();
            var site = (await created.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Id;
            var assignment = await SendAsync<AssignmentView>(admin, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
            {
                bauakteId = site, day = today, activity = "Estrich einbringen", crewId = crew, staffUserIds = new[] { lukas.Id, max.Id },
            });
            assignment.Warnings.ShouldContain("Lukas Lindner ist im Sonderurlaub.", "Die Administratorin darf die Art sehen.");
        }

        var from = monday.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var to = monday.AddDays(6).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var day = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        // ---- Unberechtigt: überall nur „Abwesend“ ------------------------------------------------------------------------------------------
        var range = await SendAsync<PlanningRange>(office, HttpMethod.Get, $"/api/v1/planning/range?from={from}&to={to}");
        foreach (var absence in range.Absences)
        {
            absence.Masked.ShouldBeTrue();
            absence.Kind.ShouldBe(AbsenceKind.Other);
            absence.Note.ShouldBeNull();
            absence.TypeId.ShouldBeNull();
            absence.Label.ShouldBe("Abwesend");
            absence.Color.ShouldBe("#9E9E9E");
        }

        range.Absences.Count.ShouldBe(2);
        range.Assignments.ShouldHaveSingleItem().Warnings.ShouldContain("Lukas Lindner ist abwesend.");
        ShouldNotRevealReasons(await TextAsync(office, $"/api/v1/planning/range?from={from}&to={to}"), "Planung");
        ShouldNotRevealReasons(await TextAsync(office, $"/api/v1/planning/cockpit?from={from}&to={to}"), "Cockpit");
        ShouldNotRevealReasons(await TextAsync(office, $"/api/v1/planning/day/{day}"), "Wer fährt wohin");
        ShouldNotRevealReasons(await TextAsync(office, $"/api/v1/planning/today?day={day}"), "Heute");
        ShouldNotRevealReasons(await TextAsync(office, $"/api/v1/planning/dispatch/{day}"), "Disposition");
        var overlay = await TextAsync(office, $"/api/v1/calendar/overlay?from={from}&to={to}&absences=true");
        overlay.ShouldContain("Lukas Lindner: Abwesend");
        ShouldNotRevealReasons(overlay, "Kalenderebene Abwesenheiten");

        var plan = await SendAsync<VacationPlan>(office, HttpMethod.Get, $"/api/v1/hr/vacation-plan?from={from}&to={to}");
        foreach (var entry in plan.Rows.Where(r => r.UserId == lukas.Id || r.UserId == max.Id).SelectMany(r => r.Entries))
        {
            entry.Masked.ShouldBeTrue();
            entry.Kind.ShouldBe(AbsenceKind.Other);
            entry.TypeId.ShouldBeNull();
            entry.Note.ShouldBeNull();
        }

        var employees = await SendAsync<List<EmployeeListItem>>(office, HttpMethod.Get, "/api/v1/staff/employees");
        employees.Single(e => e.UserId == lukas.Id).AbsentToday.ShouldBe(AbsenceKind.Other);
        employees.Single(e => e.UserId == max.Id).AbsentToday.ShouldBe(AbsenceKind.Other);
        var detail = await TextAsync(office, $"/api/v1/staff/employees/{lukasEmployee.Id}");
        ShouldNotRevealReasons(detail, "Personalakte");
        ShouldNotRevealReasons(await TextAsync(office, $"/api/v1/hr/vacation-accounts?year={today.Year}"), "Urlaubskonten");

        // Ausdrucke: Daten vor dem Zeichnen neutralisiert.
        var board = await PdfAsync(office, $"/api/v1/planning/print.pdf?from={from}&rows=people");
        board.ShouldContain("Abwesend");
        ShouldNotRevealReasons(board, "Plantafel Mitarbeiter");
        ShouldNotRevealReasons(await PdfAsync(office, $"/api/v1/planning/print.pdf?from={from}"), "Plantafel Kolonnen");
        ShouldNotRevealReasons(await PdfAsync(office, $"/api/v1/planning/work-plan.pdf?from={from}&days=7"), "Arbeitsplan");
        var timeline = await PdfAsync(office, $"/api/v1/planning/timeline.pdf?from={day}");
        timeline.ShouldContain("ABW");
        timeline.ShouldNotContain("SURL");
        ShouldNotRevealReasons(timeline, "Wochenplan");
        ShouldNotRevealReasons(await PdfAsync(office, $"/api/v1/planning/dispatch/{day}/print.pdf"), "Disposition PDF");
        var team = await PdfAsync(office, $"/api/v1/hr/vacation-plan.pdf?year={monday.Year}&month={monday.Month}");
        team.ShouldContain("A Abwesend");
        team.ShouldNotContain("SU Sonderurlaub");
        ShouldNotRevealReasons(team, "Teamkalender PDF");

        // Ändern oder löschen kann die neutrale Abwesenheit nur, wer die Art sehen darf (sonst würde sie überschrieben).
        using (var change = await office.PutAsJsonAsync($"/api/v1/planning/absences/{lukasAbsence}", new
        {
            userId = lukas.Id, from = monday, to = monday.AddDays(6), kind = "other", note = (string?)null,
        }, Ct))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using (var delete = await office.DeleteAsync($"/api/v1/planning/absences/{lukasAbsence}", Ct))
        {
            delete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // Kalenderabo (iCal) ohne Anmeldung: nur eigene Einsätze, keine Art der Abwesenheit von Kollegen.
        var feed = await SendAsync<CalendarFeedResponse>(maxClient, HttpMethod.Post, "/api/v1/calendar/feeds", new { includePlanning = true, name = "Handy" });
        using var anonymous = _factory.CreateClient();
        var ics = await anonymous.GetStringAsync(new Uri(feed.Url!).AbsolutePath, Ct);
        ics.ShouldContain("Halle West");
        ics.ShouldNotContain(SecretNote);
        ics.ShouldNotContain("Sonderurlaub");
        ics.ShouldNotContain("Grippe");

        // ---- Berechtigt: Art und Bemerkung (Krankheit nur mit „Personal verwalten“) ----------------------------------------------------------
        var visible = await SendAsync<PlanningRange>(personnel, HttpMethod.Get, $"/api/v1/planning/range?from={from}&to={to}");
        var special = visible.Absences.Single(a => a.UserId == lukas.Id);
        special.Masked.ShouldBeFalse();
        special.Kind.ShouldBe(AbsenceKind.SpecialLeave);
        special.Note.ShouldBe(SecretNote);
        special.Label.ShouldBe("Sonderurlaub");
        visible.Absences.Single(a => a.UserId == max.Id).Masked.ShouldBeTrue("Krankheit nur für die Personalverwaltung.");
        visible.Assignments.ShouldHaveSingleItem().Warnings.ShouldContain("Lukas Lindner ist im Sonderurlaub.");
        // Gedruckte Pläne hängen aus: dort steht auch für Berechtigte nur „Abwesend“, nie die Art.
        (await PdfAsync(personnel, $"/api/v1/planning/print.pdf?from={from}&rows=people")).ShouldNotContain("Sonderurlaub");
        (await PdfAsync(personnel, $"/api/v1/planning/timeline.pdf?from={day}")).ShouldNotContain("Sonderurlaub");
        var personnelPlan = await SendAsync<VacationPlan>(personnel, HttpMethod.Get, $"/api/v1/hr/vacation-plan?from={from}&to={to}");
        personnelPlan.Rows.Single(r => r.UserId == lukas.Id).Entries.ShouldHaveSingleItem().TypeId.ShouldBe(StandardAbsenceTypes.SpecialLeave);
        personnelPlan.Rows.Single(r => r.UserId == max.Id).Entries.ShouldHaveSingleItem().Masked.ShouldBeTrue();
        (await TextAsync(personnel, $"/api/v1/calendar/overlay?from={from}&to={to}&absences=true")).ShouldContain("Lukas Lindner: Sonderurlaub");
        (await PdfAsync(personnel, $"/api/v1/hr/vacation-plan.pdf?year={monday.Year}&month={monday.Month}")).ShouldContain("SU Sonderurlaub");

        var adminPlan = await SendAsync<VacationPlan>(admin, HttpMethod.Get, $"/api/v1/hr/vacation-plan?from={from}&to={to}");
        adminPlan.Rows.Single(r => r.UserId == max.Id).Entries.ShouldHaveSingleItem().TypeId.ShouldBe(StandardAbsenceTypes.Sick);

        // ---- Die eigene Abwesenheit sieht jeder vollständig ------------------------------------------------------------------------------------
        var own = await SendAsync<PlanningRange>(lukasClient, HttpMethod.Get, $"/api/v1/planning/range?from={from}&to={to}");
        own.Absences.Single(a => a.UserId == lukas.Id).Kind.ShouldBe(AbsenceKind.SpecialLeave);
        own.Absences.Single(a => a.UserId == lukas.Id).Note.ShouldBe(SecretNote);
        own.Absences.Single(a => a.UserId == max.Id).Masked.ShouldBeTrue("Fremde Abwesenheit ohne Recht.");
        var mine = await SendAsync<PlanningRange>(maxClient, HttpMethod.Get, $"/api/v1/planning/mine?from={from}&to={to}");
        mine.Absences.ShouldHaveSingleItem().Kind.ShouldBe(AbsenceKind.Sick);
        (await SendAsync<TodayPlan>(lukasClient, HttpMethod.Get, $"/api/v1/planning/today?day={day}")).MyAbsence.ShouldNotBeNull().ShouldContain("Sonderurlaub");
    }

    [Fact]
    public async Task Catalog_AdminHasRight_OfficeAndSiteDoNot_MigrationGrantsHrManagers()
    {
        Permissions.Exists(Permissions.AbsenceReasons).ShouldBeTrue();
        Permissions.All.Single(p => p.Code == Permissions.AbsenceReasons).Label.ShouldBe("Abwesenheitsgründe sehen");
        StandardRoles.Definitions.Single(d => d.Id == StandardRoles.AdministratorId).Permissions.ShouldContain(Permissions.AbsenceReasons);
        StandardRoles.Definitions.Single(d => d.Id == StandardRoles.OfficeId).Permissions.ShouldNotContain(Permissions.AbsenceReasons);
        StandardRoles.Definitions.Single(d => d.Id == StandardRoles.SiteWorkerId).Permissions.ShouldNotContain(Permissions.AbsenceReasons);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var hr = Role.Create(Guid.CreateVersion7(), "Personal alt", "", false, [Permissions.HrRead, Permissions.HrManage]);
        var planner = Role.Create(Guid.CreateVersion7(), "Disposition alt", "", false, [Permissions.PlanningRead, Permissions.HrRead]);
        db.AddRange(hr, planner);
        await db.SaveChangesAsync(Ct);

        await db.Database.ExecuteSqlRawAsync(AbwesenheitsgruendeRecht.UpSql, Ct);
        await db.Database.ExecuteSqlRawAsync(AbwesenheitsgruendeRecht.UpSql, Ct);

        async Task<HashSet<string>> Of(Guid id) =>
            (await db.Set<RoleGrant>().AsNoTracking().Where(g => g.RoleId == id).Select(g => g.Permission).ToListAsync(Ct)).ToHashSet();
        (await Of(hr.Id)).ShouldContain(Permissions.AbsenceReasons);
        (await Of(planner.Id)).ShouldNotContain(Permissions.AbsenceReasons);
        (await Of(StandardRoles.AdministratorId)).ShouldContain(Permissions.AbsenceReasons);
        (await Of(StandardRoles.OfficeId)).ShouldNotContain(Permissions.AbsenceReasons);
    }
}
