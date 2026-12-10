using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Organization;

/// <summary>
/// Modul „Erstbegehung“ ab Werk aus (Serverschalter <c>EstrichOne:Bauakten:InitialInspection</c>, Vorgabe aus): neue Installationen und
/// Installationen ohne gespeicherten Schalter beginnen ohne Erstbegehung; ein gespeicherter Schalter bleibt, wie er ist. Das automatische
/// Erstbegehungsprotokoll entsteht nur mit eingeschaltetem Modul.
/// </summary>
public sealed class InitialInspectionDefaultTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string> { ["EstrichOne:Bauakten:InitialInspection"] = "false" });
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<bool> EnabledAsync() =>
        (await _admin.GetFromJsonAsync<ModulesResponse>("/api/v1/settings/modules", TestJson.Options, Ct))!.Modules.Single(m => m.Key == AppModules.Inspections).Enabled;

    private async Task SwitchAsync(bool on)
    {
        using var response = await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { [AppModules.Inspections] = on } }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task SqlAsync(string sql)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Database.ExecuteSqlRawAsync(sql, Ct);
    }

    /// <summary>Alle Einstellungen speichern wie eine ältere Oberfläche, die den Schalter nicht mitschickt.</summary>
    private async Task SaveAllWithoutInspectionsAsync()
    {
        var current = (await _admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        var settings = current["settings"]!.AsObject();
        settings["modules"]!.AsObject().Remove("inspections");
        using var saved = await _admin.PutAsJsonAsync("/api/v1/settings",
            new JsonObject { ["settings"] = settings.DeepClone(), ["version"] = current["version"]!.DeepClone() }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task NewInstallation_ErstbegehungOff_SavedSwitchIsKept_ImplicitDefaultIsOff()
    {
        // Neue Installation: aus, in Modulen, Einstellungen und Hinweisen.
        (await EnabledAsync()).ShouldBeFalse();
        (await _admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!["settings"]!["modules"]!["inspections"]!.GetValue<bool>().ShouldBeFalse();

        // Ausdrücklich eingeschaltet: bleibt an, auch wenn eine ältere Oberfläche alle Einstellungen ohne den Schalter speichert.
        await SwitchAsync(true);
        (await EnabledAsync()).ShouldBeTrue();
        await SaveAllWithoutInspectionsAsync();
        (await EnabledAsync()).ShouldBeTrue();

        // Bestehende Installation mit gespeichertem Schalter (an): unverändert an.
        await SqlAsync("UPDATE system_settings SET data = jsonb_set(data, '{{modules,inspections}}', 'true')");
        (await EnabledAsync()).ShouldBeTrue();

        // Bestehende Installation ohne gespeicherten Schalter (nur Vorgabe): jetzt aus.
        await SqlAsync("UPDATE system_settings SET data = data #- '{{modules,inspections}}'");
        (await EnabledAsync()).ShouldBeFalse();

        // Ausdrücklich ausgeschaltet bleibt aus.
        await SwitchAsync(true);
        await SwitchAsync(false);
        (await EnabledAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task ErstbegehungOff_NoInspectionProtocol_OnStoresIt()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var bauakte = Guid.CreateVersion7();
        (await office.PushAsync(SyncClient.Op("bauakte.create", bauakte, new { title = "EFH ohne Erstbegehung" }))).Results.ShouldHaveSingleItem()
            .Status.ShouldBe(SyncOperationStatus.Applied);
        var hints = await _admin.GetStringAsync($"/api/v1/bauakten/{bauakte}/hints", Ct);
        hints.ShouldNotContain("initial_inspection_missing");

        // Älteres Gerät überträgt trotzdem eine Erstbegehung: gespeichert, aber kein Protokoll-PDF.
        (await office.PushAsync(SyncClient.Op("inspection.create", Guid.CreateVersion7(), new
        {
            bauakteId = bauakte, kind = "initialInspection", checks = new Dictionary<string, string> { ["substrate"] = "ok" },
        }))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        (await FilesAsync(bauakte)).ShouldNotContain(f => f.Folder == "Erstbegehung");

        await SwitchAsync(true);
        (await office.PushAsync(SyncClient.Op("inspection.create", Guid.CreateVersion7(), new
        {
            bauakteId = bauakte, kind = "initialInspection", checks = new Dictionary<string, string> { ["substrate"] = "ok" },
        }))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        (await FilesAsync(bauakte)).ShouldContain(f => f.Folder == "Erstbegehung" && f.OriginalName.StartsWith("Erstbegehungsprotokoll", StringComparison.Ordinal));
    }

    private async Task<List<FileResponse>> FilesAsync(Guid bauakte) =>
        (await _admin.GetFromJsonAsync<List<FileResponse>>($"/api/v1/bauakten/{bauakte}/files", TestJson.Options, Ct))!;
}
