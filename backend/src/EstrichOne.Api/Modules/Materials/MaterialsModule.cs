using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Materials.Exports;
using EstrichOne.Api.Modules.Sync.Exports;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Material, Lieferanten und Bestellungen (AP-20), Schnellbestellung aus der Bauakte (Web und Apps, offline über die Outbox).</summary>
public sealed class MaterialsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IBauakteHintSource, MaterialHints>();
        services.AddScoped<OrderPdf>();
        services.AddScoped<OrderService>();
        services.AddScoped<OrderMail>();
        services.AddScoped<ISyncOperationHandler, RequestSync>();
        services.AddScoped<RequestService>();
        services.AddScoped<RequestLinks>();
        services.AddScoped<MaterialListPdf>();
        services.AddScoped<IMaterialDirectory, MaterialDirectory>();
        services.AddScoped<IMaterialLexware, MaterialLexware>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        MaterialEndpoints.Map(api);
        OrderEndpoints.Map(api);
        OrderPdfEndpoints.Map(api);
        RequestEndpoints.Map(api);
    }
}
