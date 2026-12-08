using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Organization;

/// <summary>
/// Einstellungen › Module: „Erstbegehung“ (Hinweis, Prüfungen, Protokoll-PDF, Termine der Planung) und „Trocknung und Belegreife“
/// (Status „Trocknung“ und „Belegreif“, Vorgabe aus dem Serverschalter <c>EstrichOne:Bauakten:DryingPhases</c>, ab Werk aus).
/// Abschalten blendet aus, gespeicherte Daten bleiben und erscheinen nach dem Einschalten wieder.
/// </summary>
public sealed class ModuleInspectionDryingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string> { ["EstrichOne:Bauakten:DryingPhases"] = "false" });
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<ModulesResponse> ModulesAsync() =>
        (await _admin.GetFromJsonAsync<ModulesResponse>("/api/v1/settings/modules", TestJson.Options, Ct))!;

    private async Task SwitchAsync(string key, bool on)
    {
        using var response = await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { [key] = on } }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<JsonObject> SettingsAsync() => (await _admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;

    private static List<string> Strings(JsonNode? node) => node?.AsArray().Select(n => n!.GetValue<string>()).ToList() ?? [];

    private async Task<Guid> CreateBauakteAsync()
    {
        var id = Guid.CreateVersion7();
        using var response = await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id, title = "EFH Module" }, Ct);
        response.EnsureSuccessStatusCode();
        return id;
    }

    private Guid _worker;

    private async Task<HttpResponseMessage> PlanAsync(Guid bauakteId, Guid id, string kind, DateOnly day)
    {
        if (_worker == Guid.Empty) _worker = (await _factory.CreateUserAsync("monteur", roleIds: StandardRoles.SiteWorkerId)).Id;
        return await _admin.PutAsJsonAsync($"/api/v1/planning/assignments/{id}",
            new { bauakteId, day, activity = "Termin", startTime = "08:00:00", kind, userIds = new[] { _worker } }, Ct);
    }

    [Fact]
    public async Task Catalog_ListsErstbegehungAndDrying_DryingOffByDefault()
    {
        var modules = await ModulesAsync();
        var inspections = modules.Modules.Single(m => m.Key == AppModules.Inspections);
        inspections.Title.ShouldBe("Erstbegehung");
        inspections.Enabled.ShouldBeTrue();
        var drying = modules.Modules.Single(m => m.Key == AppModules.DryingPhases);
        drying.Title.ShouldBe("Trocknung und Belegreife");
        drying.Area.ShouldBe("site");
        drying.Enabled.ShouldBeFalse();
        drying.Core.ShouldBeFalse();
    }

    [Fact]
    public async Task Drying_SwitchOnAndOff_ControlsAvailablePhases_KeptWhenOlderClientsSaveSettings()
    {
        var before = (await SettingsAsync())["settings"]!["bauakte"]!;
        Strings(before["unavailablePhases"]).ShouldBe(["drying", "readyForCovering"]);
        Strings(before["enabledPhases"]).ShouldNotContain("drying");

        await SwitchAsync(AppModules.DryingPhases, true);
        (await ModulesAsync()).Modules.Single(m => m.Key == AppModules.DryingPhases).Enabled.ShouldBeTrue();
        var on = await SettingsAsync();
        on["settings"]!["bauakte"]!["unavailablePhases"].ShouldBeNull();
        Strings(on["settings"]!["bauakte"]!["enabledPhases"]).ShouldContain("readyForCovering");

        // Ältere Oberfläche speichert alle Einstellungen ohne den neuen Schalter: Er bleibt an.
        var settings = on["settings"]!.AsObject();
        settings["modules"]!.AsObject().Remove("dryingPhases");
        using (var saved = await _admin.PutAsJsonAsync("/api/v1/settings", new JsonObject { ["settings"] = settings.DeepClone(), ["version"] = on["version"]!.DeepClone() }, Ct))
        {
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        }

        (await ModulesAsync()).Modules.Single(m => m.Key == AppModules.DryingPhases).Enabled.ShouldBeTrue();

        await SwitchAsync(AppModules.DryingPhases, false);
        Strings((await SettingsAsync())["settings"]!["bauakte"]!["unavailablePhases"]).ShouldBe(["drying", "readyForCovering"]);
    }

    [Fact]
    public async Task Drying_SwitchedOn_StatusSelectable()
    {
        await SwitchAsync(AppModules.DryingPhases, true);
        try
        {
            var id = await CreateBauakteAsync();
            var detail = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!;
            var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{id}")
            {
                Content = JsonContent.Create(new { title = detail.Title, status = "drying", phase = "drying", customerId = (Guid?)null, responsibleUserId = detail.ResponsibleUserId }),
            };
            request.Headers.IfMatch.Add(new System.Net.Http.Headers.EntityTagHeaderValue($"\"{detail.Version}\""));
            // Von „Beauftragt“ nicht direkt auf „Trocknung“: Erst „In Ausführung“.
            var inProgress = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{id}")
            {
                Content = JsonContent.Create(new { title = detail.Title, status = "inProgress", phase = "inProgress", customerId = (Guid?)null, responsibleUserId = detail.ResponsibleUserId }),
            };
            inProgress.Headers.IfMatch.Add(new System.Net.Http.Headers.EntityTagHeaderValue($"\"{detail.Version}\""));
            using (var first = await _admin.SendAsync(inProgress, Ct))
            {
                first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync(Ct));
                var current = (await first.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
                request.Headers.IfMatch.Clear();
                request.Headers.IfMatch.Add(new System.Net.Http.Headers.EntityTagHeaderValue($"\"{current.Version}\""));
            }

            using var drying = await _admin.SendAsync(request, Ct);
            drying.StatusCode.ShouldBe(HttpStatusCode.OK, await drying.Content.ReadAsStringAsync(Ct));
            (await drying.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Phase.ShouldBe(BauaktePhase.Drying);
        }
        finally
        {
            await SwitchAsync(AppModules.DryingPhases, false);
        }
    }

    [Fact]
    public async Task Inspections_Off_NoInitialInspectionAppointments_ExistingHiddenAndBackWhenOn()
    {
        var bauakteId = await CreateBauakteAsync();
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3);
        var existing = Guid.CreateVersion7();
        using (var planned = await PlanAsync(bauakteId, existing, "initialInspection", day))
        {
            planned.StatusCode.ShouldBe(HttpStatusCode.OK, await planned.Content.ReadAsStringAsync(Ct));
        }

        using (var screed = await PlanAsync(bauakteId, Guid.CreateVersion7(), "screed", day))
        {
            screed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var range = $"/api/v1/planning/range?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}";
        await SwitchAsync(AppModules.Inspections, false);
        try
        {
            var hidden = (await _admin.GetFromJsonAsync<PlanningRange>(range, TestJson.Options, Ct))!;
            hidden.Assignments.ShouldAllBe(a => a.Kind != AssignmentKind.InitialInspection);
            hidden.Assignments.ShouldContain(a => a.Kind == AssignmentKind.Screed);

            using var rejected = await PlanAsync(bauakteId, Guid.CreateVersion7(), "initialInspection", day);
            rejected.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await rejected.ReadProblemAsync()).Code.ShouldBe(AppModules.DisabledCode);

            using var batch = await _admin.PostAsJsonAsync("/api/v1/planning/batch", new
            {
                operations = new[] { new { op = "upsert", id = Guid.CreateVersion7(), assignment = new { bauakteId, day, activity = "Termin", kind = "initialInspection", userIds = new[] { _worker } } } },
            }, Ct);
            batch.StatusCode.ShouldBe(HttpStatusCode.Conflict);

            // Erstbegehung und Protokoll: für das Büro gesperrt (Administratoren dürfen Vorhandenes lesen), kein Vermerk möglich.
            using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
            using var inspections = await office.GetAsync($"/api/v1/bauakten/{bauakteId}/inspections", Ct);
            inspections.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            using var pdf = await office.GetAsync($"/api/v1/bauakten/{bauakteId}/initial-inspection.pdf", Ct);
            pdf.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            using var waiver = await _admin.PutAsJsonAsync($"/api/v1/bauakten/{bauakteId}/initial-inspection-waiver", new { waived = true }, Ct);
            waiver.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            var hints = await _admin.GetStringAsync($"/api/v1/bauakten/{bauakteId}/hints", Ct);
            hints.ShouldNotContain("initial_inspection_missing");
        }
        finally
        {
            await SwitchAsync(AppModules.Inspections, true);
        }

        var back = (await _admin.GetFromJsonAsync<PlanningRange>(range, TestJson.Options, Ct))!;
        back.Assignments.ShouldContain(a => a.Id == existing && a.Kind == AssignmentKind.InitialInspection);
    }
}
