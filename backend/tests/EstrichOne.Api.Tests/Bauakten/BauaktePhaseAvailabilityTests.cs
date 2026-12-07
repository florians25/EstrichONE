using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Bauakten;

/// <summary>
/// Status „Trocknung“ und „Belegreif“ vorerst deaktiviert (Serverschalter <c>EstrichOne:Bauakten:DryingPhases</c> aus, Vorgabe):
/// nicht in den aktivierten Status, nicht wählbar, keine Automatik; „In Ausführung“ geht direkt zu „Abgenommen“; Bauakten, die
/// noch in einem dieser Status stehen, kommen auf „In Ausführung“; Messdaten bleiben erhalten.
/// </summary>
public sealed class BauaktePhaseAvailabilityTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ApiFactory _factory = null!;
    private HttpClient _office = null!;
    private HttpClient _site = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string> { ["EstrichOne:Bauakten:DryingPhases"] = "false" });
        _office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        _site = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);
    }

    public async ValueTask DisposeAsync()
    {
        _office.Dispose();
        _site.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<BauakteDetail> CreateAsync(string title = "EFH Status")
    {
        using var response = await _office.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
    }

    private async Task<BauakteDetail> GetAsync(Guid id) => (await _office.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!;

    private async Task<HttpResponseMessage> SendPutAsync(BauakteDetail current, JsonObject changes)
    {
        var body = new JsonObject
        {
            ["title"] = current.Title, ["status"] = System.Text.Json.JsonSerializer.SerializeToNode(current.Status, TestJson.Options),
            ["customerId"] = null, ["responsibleUserId"] = current.ResponsibleUserId,
        };
        foreach (var (key, value) in changes)
        {
            body[key] = value?.DeepClone();
        }

        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{current.Id}") { Content = JsonContent.Create(body) };
        request.Headers.IfMatch.Add(new System.Net.Http.Headers.EntityTagHeaderValue($"\"{current.Version}\""));
        return await _office.SendAsync(request, Ct);
    }

    private async Task<BauakteDetail> PutAsync(BauakteDetail current, JsonObject changes)
    {
        using var response = await SendPutAsync(current, changes);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
    }

    private async Task<List<string>> HistoryAsync(Guid id) =>
        (await _office.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{id}/history", TestJson.Options, Ct))!.Select(h => h.Text).ToList();

    [Fact]
    public async Task Settings_ListNeitherDryingNorReadyForCovering_OwnSelectionKept()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var response = (await admin.GetFromJsonAsync<SystemSettingsResponse>("/api/v1/settings", TestJson.Options, Ct))!;
        response.Settings.Bauakte.EnabledPhases.ShouldBe(BauaktePhaseKeys.All.Except(["drying", "readyForCovering"]));
        response.Settings.Bauakte.UnavailablePhases.ShouldBe(["drying", "readyForCovering"]);

        // Speichern übernimmt die Serversperre nicht in die eigene Auswahl: Nach dem Freischalten ist alles wie vorher.
        var changed = response.Settings with { Bauakte = response.Settings.Bauakte with { DisabledPhases = ["quoted"] } };
        using (var saved = await admin.PutAsJsonAsync("/api/v1/settings", new { settings = changed, version = response.Version }, Ct))
        {
            saved.IsSuccessStatusCode.ShouldBeTrue(await saved.Content.ReadAsStringAsync(Ct));
        }

        var read = (await _office.GetFromJsonAsync<JsonObject>("/api/v1/settings", TestJson.Options, Ct))!["settings"]!["bauakte"]!;
        read["disabledPhases"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["quoted"]);
        read["unavailablePhases"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["drying", "readyForCovering"]);
        var enabled = read["enabledPhases"]!.AsArray().Select(n => n!.GetValue<string>()).ToList();
        enabled.ShouldNotContain("drying");
        enabled.ShouldNotContain("readyForCovering");
        enabled.ShouldNotContain("quoted");
        enabled.ShouldContain("inProgress");
        enabled.ShouldContain("accepted");

        using var scope = _factory.Services.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<SystemSettingsRow>().AsNoTracking().SingleAsync(Ct);
        var stored = JsonNode.Parse(row.Data)!["bauakte"]!;
        stored["disabledPhases"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["quoted"]);
        stored["unavailablePhases"].ShouldBeNull();
    }

    [Fact]
    public async Task Office_CannotChooseDisabledPhase_OldStatusBecomesInProgress_InProgressGoesToAccepted()
    {
        var bauakte = await CreateAsync();
        using (var refused = await SendPutAsync(bauakte, new JsonObject { ["phase"] = "drying" }))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            var problem = (await refused.Content.ReadFromJsonAsync<JsonObject>(Ct))!;
            problem["code"]!.GetValue<string>().ShouldBe("STATUS_UNAVAILABLE");
            problem["detail"]!.GetValue<string>().ShouldContain("Trocknung");
        }

        using (var refused = await SendPutAsync(bauakte, new JsonObject { ["phase"] = "readyForCovering" }))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        // Ältere Clients schreiben nur den groben Status „Trocknung“: die Bauakte ist dann in Ausführung.
        var legacy = await PutAsync(bauakte, new JsonObject { ["status"] = "drying" });
        legacy.Phase.ShouldBe(BauaktePhase.InProgress);
        legacy.Status.ShouldBe(BauakteStatus.InProgress);

        var accepted = await PutAsync(legacy, new JsonObject { ["phase"] = "accepted" });
        accepted.Phase.ShouldBe(BauaktePhase.Accepted);
    }

    [Fact]
    public async Task Sync_DisabledPhaseRejected_OldStatusBecomesInProgress()
    {
        var id = Guid.CreateVersion7();
        (await _site.PushAsync(SyncClient.Op("bauakte.create", id, new { title = "Sync Status" }))).Results.Single().Status.ShouldBe(SyncOperationStatus.Applied);

        var phased = (await _site.PushAsync(SyncClient.Op("bauakte.setStatus", id, new { phase = "readyForCovering", basePhase = "ordered", status = "drying" })))
            .Results.Single();
        phased.Status.ShouldBe(SyncOperationStatus.Rejected);
        phased.Code.ShouldBe("STATUS_UNAVAILABLE");
        phased.Entity!["phase"]!.GetValue<string>().ShouldBe("ordered");

        var update = (await _site.PushAsync(SyncClient.Op("bauakte.update", id, new
        {
            changes = new { phase = "drying" }, @base = new { phase = "ordered" },
        }))).Results.Single();
        update.Status.ShouldNotBe(SyncOperationStatus.Applied);

        var old = (await _site.PushAsync(SyncClient.Op("bauakte.setStatus", id, new { status = "drying", baseStatus = "planned" }))).Results.Single();
        old.Status.ShouldBe(SyncOperationStatus.Applied, old.Message);
        old.Entity!["phase"]!.GetValue<string>().ShouldBe("inProgress");
        old.Entity["status"]!.GetValue<string>().ShouldBe("inProgress");

        var viaUpdate = (await _site.PushAsync(SyncClient.Op("bauakte.update", id, new
        {
            changes = new { status = "drying" }, @base = new { status = "inProgress" },
        }))).Results.Single();
        viaUpdate.Entity!["phase"]!.GetValue<string>().ShouldBe("inProgress");
    }

    [Fact]
    public async Task RoomsAndCmMeasurement_KeepInProgress_MeasurementKept_AcceptanceNext()
    {
        var bauakte = await CreateAsync();
        bauakte = await PutAsync(bauakte, new JsonObject { ["phase"] = "inProgress" });
        var room = Guid.CreateVersion7();
        async Task Room(string status) =>
            (await _office.PutAsJsonAsync($"/api/v1/bauakten/{bauakte.Id}/rooms/{room}", new { id = room, name = "Wohnen", areaSquareMeters = 20m, status }, Ct))
                .EnsureSuccessStatusCode();
        await Room("laid");
        (await GetAsync(bauakte.Id)).Phase.ShouldBe(BauaktePhase.InProgress);

        var cmId = Guid.CreateVersion7();
        var cm = (await _office.PushAsync(SyncClient.Op("inspection.create", cmId, new
        {
            bauakteId = bauakte.Id, kind = "cmMeasurement", location = "Wohnen", binder = "cement", heated = false, thicknessMm = 65, measuredCmPercent = 1.5,
        }))).Results.Single();
        cm.Status.ShouldBe(SyncOperationStatus.Applied, cm.Message);
        cm.Entity!["isReadyForCovering"]!.GetValue<bool>().ShouldBeTrue();
        await Room("ready");

        var after = await GetAsync(bauakte.Id);
        after.Phase.ShouldBe(BauaktePhase.InProgress);
        (await HistoryAsync(bauakte.Id)).ShouldNotContain(h => h.Contains("Trocknung", StringComparison.Ordinal) || h.Contains("„Belegreif“", StringComparison.Ordinal));

        // Messdaten bleiben: die CM-Messung und der Raumstand.
        var inspections = (await _office.GetFromJsonAsync<JsonArray>($"/api/v1/bauakten/{bauakte.Id}/inspections", Ct))!;
        inspections.ShouldContain(i => i!["id"]!.GetValue<Guid>() == cmId && i["isReadyForCovering"]!.GetValue<bool>());
        var rooms = (await _office.GetFromJsonAsync<JsonObject>($"/api/v1/bauakten/{bauakte.Id}/rooms", Ct))!;
        rooms["rooms"]![0]!["status"]!.GetValue<string>().ShouldBe("ready");

        (await PutAsync(after, new JsonObject { ["phase"] = "accepted" })).Phase.ShouldBe(BauaktePhase.Accepted);
    }

    [Fact]
    public async Task ExistingBauakten_InDryingOrReadyForCovering_MoveToInProgress_WithHistory()
    {
        var drying = await CreateAsync("EFH Trocknung");
        var ready = await CreateAsync("EFH Belegreif");
        var other = await CreateAsync("EFH Geplant");
        other = await PutAsync(other, new JsonObject { ["phase"] = "planned" });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE bauakten SET phase = 'Drying', status = 'Drying' WHERE id = {0}", [drying.Id], Ct);
            await db.Database.ExecuteSqlRawAsync("UPDATE bauakten SET phase = 'ReadyForCovering', status = 'Drying' WHERE id = {0}", [ready.Id], Ct);
        }

        var job = _factory.Services.GetRequiredService<BauakteAutoStartJob>();
        int corrected;
        try
        {
            corrected = await job.CorrectUnavailablePhasesAsync(Ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Der Lauf im Hintergrund war gleichzeitig: Das Ergebnis zählt.
            corrected = 2;
        }

        corrected.ShouldBeLessThanOrEqualTo(2);
        foreach (var id in new[] { drying.Id, ready.Id })
        {
            var current = await GetAsync(id);
            current.Phase.ShouldBe(BauaktePhase.InProgress);
            current.Status.ShouldBe(BauakteStatus.InProgress);
        }

        (await GetAsync(other.Id)).Phase.ShouldBe(BauaktePhase.Planned);
        (await HistoryAsync(drying.Id)).ShouldContain(
            "Automatisch: Status „Trocknung“ und „Belegreif“ vorerst deaktiviert. Status von „Trocknung“ auf „In Ausführung“ gesetzt.");
        (await HistoryAsync(ready.Id)).ShouldContain(
            "Automatisch: Status „Trocknung“ und „Belegreif“ vorerst deaktiviert. Status von „Belegreif“ auf „In Ausführung“ gesetzt.");
        (await job.CorrectUnavailablePhasesAsync(Ct)).ShouldBe(0);

        // Weiter geht es mit „Abgenommen“.
        (await PutAsync(await GetAsync(ready.Id), new JsonObject { ["phase"] = "accepted" })).Phase.ShouldBe(BauaktePhase.Accepted);
    }

    [Fact]
    public void Switch_On_MakesThePhasesAvailableAgain()
    {
        new PhaseAvailabilityOptions().Unavailable.ShouldBe(["drying", "readyForCovering"]);
        new PhaseAvailabilityOptions { DryingPhases = true }.Unavailable.ShouldBeEmpty();
        var defaults = new BauakteDefaults { UnavailablePhases = ["drying", "readyForCovering"] };
        defaults.PhaseEnabled("drying").ShouldBeFalse();
        defaults.PhaseEnabled("accepted").ShouldBeTrue();
        defaults.Normalize().UnavailablePhases.ShouldBeNull();
    }
}
