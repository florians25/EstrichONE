using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Audit;
using EstrichOne.Api.Modules.Lexware;
using EstrichOne.Api.Modules.Materials;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Materials;

/// <summary>
/// Mehrere Artikel des Materialstamms auf einmal entfernen: Unbenutzte werden gelöscht, Artikel aus Bestellungen oder
/// „Artikel und Leistungen“ nur inaktiv gesetzt (Daten bleiben vollständig); nur mit „Material verwalten“.
/// </summary>
public sealed class MaterialBulkRemoveTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static async Task<MaterialResponse> MaterialAsync(HttpClient client, string name)
    {
        var id = Guid.CreateVersion7();
        using var response = await client.PutAsJsonAsync($"/api/v1/materials/{id}", new { id, name, category = "screed", unit = "Sack", price = 6.45m }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<MaterialResponse>(TestJson.Options, Ct))!;
    }

    [Fact]
    public async Task BulkRemove_DeletesUnused_DeactivatesUsed_ReportsCounts()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var free1 = await MaterialAsync(office, "Haftbrücke Eimer");
        var free2 = await MaterialAsync(office, "Folie PE 0,2 mm");
        var ordered = await MaterialAsync(office, "Zementestrich CT-C25-F4 Sackware");
        var catalogued = await MaterialAsync(office, "Randdämmstreifen 8 mm");

        var supplierId = Guid.CreateVersion7();
        using (var supplier = await office.PutAsJsonAsync($"/api/v1/suppliers/{supplierId}", new { id = supplierId, name = "Baustoffhandel Muster KG" }, Ct))
        {
            supplier.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var orderId = Guid.CreateVersion7();
        using (var order = await office.PutAsJsonAsync($"/api/v1/material-orders/{orderId}", new
        {
            id = orderId, supplierId,
            lines = new object[] { new { id = Guid.CreateVersion7(), materialId = ordered.Id, description = ordered.Name, quantity = 10, unit = "Sack" } },
        }, Ct))
        {
            order.StatusCode.ShouldBe(HttpStatusCode.OK, await order.Content.ReadAsStringAsync(Ct));
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            db.Add(new CatalogItem { Id = Guid.CreateVersion7(), Title = "Randdämmstreifen", Kind = CatalogItemKind.Product, MaterialId = catalogued.Id });
            await db.SaveChangesAsync(Ct);
        }

        using var response = await office.PostAsJsonAsync("/api/v1/materials/bulk-remove",
            new { ids = new[] { free1.Id, free2.Id, ordered.Id, catalogued.Id, Guid.CreateVersion7() } }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var result = (await response.Content.ReadFromJsonAsync<BulkRemoveMaterialsResponse>(TestJson.Options, Ct))!;
        (result.Deleted, result.Deactivated, result.NotFound).ShouldBe((2, 2, 1));
        result.Items.Single(i => i.Id == ordered.Id).Reason.ShouldBe("Verwendet in Bestellungen");
        result.Items.Single(i => i.Id == catalogued.Id).Reason.ShouldBe("Verwendet in Artikel und Leistungen");

        var all = (await office.GetFromJsonAsync<List<MaterialResponse>>("/api/v1/materials?includeInactive=true", TestJson.Options, Ct))!;
        all.Select(m => m.Id).ShouldNotContain(free1.Id);
        all.Select(m => m.Id).ShouldNotContain(free2.Id);
        all.Single(m => m.Id == ordered.Id).IsActive.ShouldBeFalse();
        all.Single(m => m.Id == catalogued.Id).IsActive.ShouldBeFalse();
        (await office.GetFromJsonAsync<List<MaterialResponse>>("/api/v1/materials", TestJson.Options, Ct))!.ShouldBeEmpty();

        // Die Bestellung behält ihre Position mit Verweis auf den Artikel.
        var order2 = await office.GetFromJsonAsync<OrderResponse>($"/api/v1/material-orders/{orderId}", TestJson.Options, Ct);
        order2!.Lines.ShouldHaveSingleItem().MaterialId.ShouldBe(ordered.Id);

        await using var check = _factory.Services.CreateAsyncScope();
        (await check.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<AuditEvent>().AsNoTracking()
            .CountAsync(e => e.Action == "materials.bulk_removed", Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task BulkRemove_NeedsManagePermission_AndAtLeastOneId()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var material = await MaterialAsync(office, "Zementestrich");
        using var worker = await _factory.CreateClientAsAsync("monteur", StandardRoles.SiteWorkerId);
        using (var denied = await worker.PostAsJsonAsync("/api/v1/materials/bulk-remove", new { ids = new[] { material.Id } }, Ct))
        {
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var empty = await office.PostAsJsonAsync("/api/v1/materials/bulk-remove", new { ids = Array.Empty<Guid>() }, Ct);
        empty.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }
}
