using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Measurements;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Measurements;

/// <summary>Aufmaß über die Schnittstelle: anlegen aus Räumen, speichern, abschließen, sperren, übernehmen, Normenverzeichnis, Rechte und Modul.</summary>
public sealed class MeasurementApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private async Task<Guid> BauakteAsync()
    {
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id, title = "Halle Nord", street = "Hauptstraße 1", postalCode = "84028", city = "Landshut" }, Ct))
            .EnsureSuccessStatusCode();
        return id;
    }

    private async Task<MeasurementDto> CreateAsync(Guid bauakte, bool fromRooms = true) =>
        await ReadAsync<MeasurementDto>(await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/measurements", new { id = Guid.CreateVersion7(), fromRooms }, Ct));

    private Task<HttpResponseMessage> SaveAsync(MeasurementDto sheet, IReadOnlyList<MeasurementArea> areas, Guid? norm = null) =>
        _admin.PutAsJsonAsync($"/api/v1/measurements/{sheet.Id}",
            new SaveMeasurementRequest(sheet.Version, sheet.Title, sheet.MeasuredOn, sheet.Basis, null, norm, areas), TestJson.Options, Ct);

    private static MeasurementArea NewArea(string name, string expression) =>
        new(Guid.CreateVersion7(), null, "EG", name, null, 60, true, [], [new MeasurementLine(MeasurementKind.Area, null, 1, expression)]);

    [Fact]
    public async Task Sheet_FromRooms_SaveFinalizeLockReopenAndApply()
    {
        var bauakte = await BauakteAsync();
        var room = Guid.CreateVersion7();
        (await _admin.PutAsJsonAsync($"/api/v1/bauakten/{bauakte}/rooms/{room}",
            new { id = room, name = "Halle", floor = "EG", areaSquareMeters = 120.5m, thicknessMillimeters = 70, underfloorHeating = true, status = "planned", notes = "Tor beachten" }, Ct))
            .EnsureSuccessStatusCode();
        var sheet = await CreateAsync(bauakte);
        sheet.Number.ShouldBe(1);
        sheet.Rules.ShouldSatisfyAllConditions(r => r.Edition.ShouldBe("2023-09"), r => r.OpeningLimit.ShouldBe(0.10m), r => r.InterruptionLimit.ShouldBe(1.00m));
        sheet.Areas.Single().ShouldSatisfyAllConditions(a => a.RoomId.ShouldBe(room), a => a.Heated.ShouldBeTrue(), a => a.Lines.Single().Expression.ShouldBe("120,5"));

        var changed = await ReadAsync<MeasurementDto>(await SaveAsync(sheet,
            [sheet.Areas[0] with { Lines = [new(MeasurementKind.Area, null, 1, "12*10"), new(MeasurementKind.Opening, "Stütze", 1, "0,5*0,5")] }, NewArea("Büro", "4*3")]));
        changed.Result.Net.ShouldBe(131.75m);
        using (var stale = await SaveAsync(sheet, sheet.Areas))
        {
            stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        }

        var applied = await ReadAsync<MeasurementDto>(await _admin.PostAsync(new Uri($"/api/v1/measurements/{sheet.Id}/apply-rooms", UriKind.Relative), null, Ct));
        applied.Areas.ShouldAllBe(a => a.RoomId != null);
        var rooms = (await _admin.GetFromJsonAsync<RoomOverview>($"/api/v1/bauakten/{bauakte}/rooms", TestJson.Options, Ct))!;
        rooms.TotalAreaSquareMeters.ShouldBe(131.75m);
        rooms.Rooms.Single(r => r.Id == room).Notes.ShouldBe("Tor beachten");

        var final = await ReadAsync<MeasurementDto>(await _admin.PostAsync(new Uri($"/api/v1/measurements/{sheet.Id}/finalize", UriKind.Relative), null, Ct));
        final.Status.ShouldBe(MeasurementStatus.Final);
        final.FileId.ShouldNotBeNull();
        using (var pdf = await _admin.GetAsync(new Uri($"/api/v1/files/{final.FileId}/content", UriKind.Relative), Ct))
        {
            pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using (var locked = await SaveAsync(final, final.Areas))
        {
            (await locked.ReadProblemAsync()).Code.ShouldBe("MEASUREMENT_FINAL");
        }

        using (var delete = await _admin.DeleteAsync(new Uri($"/api/v1/measurements/{sheet.Id}", UriKind.Relative), Ct))
        {
            delete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        }

        (await ReadAsync<MeasurementDto>(await _admin.PostAsync(new Uri($"/api/v1/measurements/{sheet.Id}/reopen", UriKind.Relative), null, Ct))).Status.ShouldBe(MeasurementStatus.Draft);
        using var excel = await _admin.GetAsync(new Uri($"/api/v1/measurements/{sheet.Id}/sheet.xlsx", UriKind.Relative), Ct);
        excel.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task IncompleteSheet_CannotBeFinalized()
    {
        var sheet = await CreateAsync(await BauakteAsync(), fromRooms: false);
        var saved = await ReadAsync<MeasurementDto>(await SaveAsync(sheet, [NewArea("Büro", "4*")]));
        saved.Result.HasProblems.ShouldBeTrue();
        using var response = await _admin.PostAsync(new Uri($"/api/v1/measurements/{sheet.Id}/finalize", UriKind.Relative), null, Ct);
        (await response.ReadProblemAsync()).Code.ShouldBe("MEASUREMENT_INCOMPLETE");
    }

    [Fact]
    public async Task Norms_DraftIsNeverABasis_AndOldSheetsKeepTheirEdition()
    {
        var norms = (await _admin.GetFromJsonAsync<List<NormEditionDto>>("/api/v1/norms", TestJson.Options, Ct))!;
        norms.Single(n => n.Standard == "DIN 18202" && n.Edition == "2019-07").Status.ShouldBe(NormStatus.Valid);
        norms.Single(n => n.Standard == "DIN 18202" && n.Edition == "2026-08").Status.ShouldBe(NormStatus.Draft);
        norms.Single(n => n.Standard == "DIN 18560-4" && n.Edition == "2026-12").Status.ShouldBe(NormStatus.Valid);
        norms.Count(n => n.BillingBasis).ShouldBe(1);

        var bauakte = await BauakteAsync();
        var old = await CreateAsync(bauakte, fromRooms: false);
        var draft = await ReadAsync<NormEditionDto>(await _admin.PostAsJsonAsync("/api/v1/norms", new
        {
            standard = "ATV DIN 18353", edition = "2030-01", title = "VOB Teil C: Estricharbeiten", status = "draft", openingLimit = 0.5m, interruptionLimit = 2m,
        }, Ct));
        using (var refused = await SaveAsync(old, [NewArea("Büro", "4*3")], draft.Id))
        {
            (await refused.ReadProblemAsync()).Code.ShouldBe("NORM_NOT_USABLE");
        }

        (await CreateAsync(bauakte, fromRooms: false)).Rules.Edition.ShouldBe("2023-09");
        await ReadAsync<NormEditionDto>(await _admin.PutAsJsonAsync($"/api/v1/norms/{draft.Id}", new
        {
            standard = "ATV DIN 18353", edition = "2030-01", title = "VOB Teil C: Estricharbeiten", status = "valid", openingLimit = 0.5m, interruptionLimit = 2m,
        }, Ct));
        (await CreateAsync(bauakte, fromRooms: false)).Rules.ShouldSatisfyAllConditions(r => r.Edition.ShouldBe("2030-01"), r => r.OpeningLimit.ShouldBe(0.5m));
        (await _admin.GetFromJsonAsync<MeasurementDto>($"/api/v1/measurements/{old.Id}", TestJson.Options, Ct))!.Rules.Edition.ShouldBe("2023-09");
    }

    [Fact]
    public async Task WorkersSeeNothing_AndSwitchedOffModuleIsClosed()
    {
        var bauakte = await BauakteAsync();
        using var worker = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);
        using (var denied = await worker.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/measurements", UriKind.Relative), Ct))
        {
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["measurements"] = false } }, Ct)).EnsureSuccessStatusCode();
        using var closed = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/measurements", new { id = Guid.CreateVersion7(), fromRooms = false }, Ct);
        (await closed.ReadProblemAsync()).Code.ShouldBe("MODULE_DISABLED");
    }
}
