using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Materials;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Organization;

/// <summary>
/// Lager mit eigenem Standort: Standard wie Firmensitz (bestehende Installationen unverändert), Übernahme der früheren Lageradresse aus den
/// Materialeinstellungen, eigene Anschrift mit Zeiten und Ansprechpartner für „Lieferung ins Lager“, Standortermittlung und Lagerplatz im Materialstamm.
/// </summary>
public sealed class WarehouseTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICompanyProfiles>().CreateAsync("Estrichbau Beispiel GmbH", Ct);
            await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().SaveChangesAsync(Ct);
        }

        using var company = await _admin.PutAsJsonAsync("/api/v1/company", new
        {
            name = "Estrichbau Beispiel GmbH", street = "Werkstraße 1", postalCode = "12345", city = "Beispielstadt", phone = "0123 4567",
        }, Ct);
        company.StatusCode.ShouldBe(HttpStatusCode.OK, $"{(int)company.StatusCode} {await company.Content.ReadAsStringAsync(Ct)}");
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task SaveWarehouseAsync(object warehouse)
    {
        var current = (await _admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        var settings = current["settings"]!.AsObject();
        settings["warehouse"] = JsonSerializerNode(warehouse);
        using var saved = await _admin.PutAsJsonAsync("/api/v1/settings", new { settings, version = current["version"]!.GetValue<long>() }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    private static JsonNode JsonSerializerNode(object value) => System.Text.Json.JsonSerializer.SerializeToNode(value, TestJson.Options)!;

    [Fact]
    public async Task Default_IsTheCompanyAddress_ForEveryone()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var warehouse = await office.GetFromJsonAsync<WarehouseResponse>("/api/v1/company/warehouse", TestJson.Options, Ct);
        warehouse.ShouldBe(new WarehouseResponse("Lager", true, "Werkstraße 1", "12345", "Beispielstadt", "0123 4567", null, null, null, null));
        var settings = await office.GetFromJsonAsync<SystemSettingsResponse>("/api/v1/settings", TestJson.Options, Ct);
        settings!.Settings.Warehouse.UseCompanyAddress.ShouldBeTrue();
    }

    [Fact]
    public void LegacyWarehouseAddress_FromMaterialSettings_BecomesTheOwnAddress()
    {
        var legacy = SystemSettingsStore.Parse("""
            {"materials":{"warehouseName":"Betriebshof","warehouseStreet":"Industriestraße 4","warehousePostalCode":"84030","warehouseCity":"Ergolding"}}
            """);
        legacy.Warehouse.ShouldBe(new WarehouseSettings
        {
            UseCompanyAddress = false, Name = "Betriebshof", Street = "Industriestraße 4", PostalCode = "84030", City = "Ergolding",
        });
        legacy.Materials.WarehouseStreet.ShouldBeNull();

        // Nur eine Bezeichnung: weiter am Firmensitz.
        var named = SystemSettingsStore.Parse("""{"materials":{"warehouseName":"Halle"}}""");
        named.Warehouse.UseCompanyAddress.ShouldBeTrue();
        named.Warehouse.Name.ShouldBe("Halle");

        // Gepflegtes Lager hat Vorrang vor Altwerten; ungültige Koordinaten entfallen.
        var both = SystemSettingsStore.Parse("""
            {"materials":{"warehouseStreet":"Alt 1"},"warehouse":{"useCompanyAddress":false,"street":" Neu 2 ","city":"Ort","latitude":95,"longitude":12}}
            """);
        both.Warehouse.Street.ShouldBe("Neu 2");
        both.Warehouse.Latitude.ShouldBeNull();

        var resolved = WarehouseLocation.Resolve(both.Warehouse with { Phone = null }, new CompanyInfo("Firma", "Werkstraße 1", "12345", "Sitz", "0123", null, null));
        resolved.ShouldSatisfyAllConditions(
            w => w.AtCompanyAddress.ShouldBeFalse(), w => w.Street.ShouldBe("Neu 2"), w => w.Phone.ShouldBeNull(), w => w.Label.ShouldBe("Lager, Neu 2, Ort"));
    }

    [Fact]
    public async Task OwnAddress_GoesIntoTheOrderCatalog_AndAWarehouseOrder()
    {
        await SaveWarehouseAsync(new
        {
            useCompanyAddress = false, name = "Lager Nord", street = "Industriestraße 4", postalCode = "84030", city = "Ergolding", phone = "0871 555",
            contactName = "Max Lager", hours = "Mo bis Fr 6:30 bis 16:00 Uhr", latitude = 48.55, longitude = 12.21,
        });
        var warehouse = await _admin.GetFromJsonAsync<WarehouseResponse>("/api/v1/company/warehouse", TestJson.Options, Ct);
        warehouse.ShouldBe(new WarehouseResponse("Lager Nord", false, "Industriestraße 4", "84030", "Ergolding", "0871 555", "Max Lager",
            "Mo bis Fr 6:30 bis 16:00 Uhr", 48.55, 12.21));

        var catalog = await _admin.GetFromJsonAsync<OrderCatalogResponse>("/api/v1/material-orders/catalog", TestJson.Options, Ct);
        catalog!.Warehouse.ShouldBe(new OrderAddress("Lager Nord", "Industriestraße 4", "84030", "Ergolding", "0871 555", "Max Lager", "Mo bis Fr 6:30 bis 16:00 Uhr"));

        var supplier = Guid.CreateVersion7();
        (await _admin.PutAsJsonAsync($"/api/v1/suppliers/{supplier}", new { id = supplier, name = "Baustoffe Nord GmbH" }, Ct)).EnsureSuccessStatusCode();
        var id = Guid.CreateVersion7();
        using var saved = await _admin.PutAsJsonAsync($"/api/v1/material-orders/{id}", new
        {
            id, supplierId = supplier, deliveryTarget = "warehouse",
            lines = new[] { new { id = Guid.CreateVersion7(), description = "Folie PE 0,2 mm", quantity = 2m, unit = "Rolle" } },
        }, TestJson.Options, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var order = (await saved.Content.ReadFromJsonAsync<OrderResponse>(TestJson.Options, Ct))!;
        order.ShouldSatisfyAllConditions(
            o => o.DeliveryStreet.ShouldBe("Industriestraße 4"), o => o.DeliveryCity.ShouldBe("Ergolding"), o => o.SiteContact.ShouldBe("Max Lager, 0871 555"));

        var pdf = await _admin.GetByteArrayAsync($"/api/v1/material-orders/{id}/pdf", Ct);
        var text = PdfText.Flow(pdf);
        text.ShouldContain("Lager Nord");
        text.ShouldContain("Warenannahme");
        text.ShouldContain("6:30 bis 16:00 Uhr");

        // Zurück auf „wie Firmensitz“: Anschrift wieder vom Firmensitz.
        await SaveWarehouseAsync(new { useCompanyAddress = true });
        (await _admin.GetFromJsonAsync<WarehouseResponse>("/api/v1/company/warehouse", TestJson.Options, Ct))!.Street.ShouldBe("Werkstraße 1");
    }

    [Fact]
    public async Task Locate_UsesTheGeocoder_AndNeedsSettingsRights()
    {
        _factory.Geocoder.Found("Industriestraße 4", 48.5512, 12.2101);
        using var found = await _admin.PostAsJsonAsync("/api/v1/map/locate", new { street = "Industriestraße 4", postalCode = "84030", city = "Ergolding" }, Ct);
        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await found.Content.ReadFromJsonAsync<LocateAddressResponse>(TestJson.Options, Ct)).ShouldBe(new LocateAddressResponse(48.5512, 12.2101));

        using var incomplete = await _admin.PostAsJsonAsync("/api/v1/map/locate", new { city = "Ergolding" }, Ct);
        incomplete.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var unknown = await _admin.PostAsJsonAsync("/api/v1/map/locate", new { street = "Nirgendwo 1", city = "Ergolding" }, Ct);
        (await unknown.ReadProblemAsync()).Code.ShouldBe("ADDRESS_NOT_FOUND");

        using var office = await _factory.CreateClientAsAsync("buero.karte", StandardRoles.OfficeId);
        using var denied = await office.PostAsJsonAsync("/api/v1/map/locate", new { street = "Industriestraße 4", city = "Ergolding" }, Ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task StorageLocation_IsSaved_KeptWithoutValue_AndClearedWhenEmpty()
    {
        var id = Guid.CreateVersion7();
        async Task<MaterialResponse> SaveAsync(object body)
        {
            using var response = await _admin.PutAsJsonAsync($"/api/v1/materials/{id}", body, TestJson.Options, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<MaterialResponse>(TestJson.Options, Ct))!;
        }

        (await SaveAsync(new { id, name = "Zementestrich", category = "screed", unit = "Sack", storageLocation = " A1-02 " })).StorageLocation.ShouldBe("A1-02");
        (await SaveAsync(new { id, name = "Zementestrich 40 kg", category = "screed", unit = "Sack" })).StorageLocation.ShouldBe("A1-02");
        (await SaveAsync(new { id, name = "Zementestrich 40 kg", category = "screed", unit = "Sack", storageLocation = "" })).StorageLocation.ShouldBeNull();
    }
}
