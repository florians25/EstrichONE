using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EstrichOne.Api.Modules.Organization;

internal sealed class Warehouses(ISystemSettings settings, ICompanyProfiles companies) : IWarehouses
{
    public async Task<WarehouseLocation> GetAsync(CancellationToken cancellationToken)
    {
        var all = await settings.GetAsync(cancellationToken);
        var company = all.Warehouse.UseCompanyAddress ? await companies.GetProfileAsync(cancellationToken) : null;
        return WarehouseLocation.Resolve(all.Warehouse, company);
    }
}

/// <summary>Wirksames Lager für Web und Apps (Karte, Bestellung, Kommissionierung).</summary>
public sealed record WarehouseResponse(string Name, bool AtCompanyAddress, string? Street, string? PostalCode, string? City, string? Phone,
    string? ContactName, string? Hours, double? Latitude, double? Longitude);

internal static class WarehouseEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/company/warehouse", GetAsync).WithTags("Firmendaten").WithName("GetWarehouse")
            .WithSummary("Wirksames Lager (eigene Anschrift oder Firmensitz) mit Standort, für alle Angemeldeten lesbar");
    }

    private static async Task<Ok<WarehouseResponse>> GetAsync(IWarehouses warehouses, CancellationToken cancellationToken)
    {
        var w = await warehouses.GetAsync(cancellationToken);
        return TypedResults.Ok(new WarehouseResponse(w.Name, w.AtCompanyAddress, w.Street, w.PostalCode, w.City, w.Phone, w.ContactName, w.Hours,
            w.Latitude, w.Longitude));
    }
}
