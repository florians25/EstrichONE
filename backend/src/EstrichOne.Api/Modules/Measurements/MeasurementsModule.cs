using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Modules;

namespace EstrichOne.Api.Modules.Measurements;

/// <summary>
/// Digitales Aufmaß: Flächen, Aussparungen, Fugen, Dicken und Stückzahlen je Bauakte, gerechnet nach der gewählten Ausgabe der
/// ATV DIN 18353 (Normenverzeichnis mit Ausgaben und Stand), PDF und Excel. Schaltbar über Einstellungen, Module.
/// </summary>
public sealed class MeasurementsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration) => services.AddScoped<IDataInitializer, NormEditionSeed>();

    public void MapEndpoints(IEndpointRouteBuilder api) => MeasurementEndpoints.Map(api);
}
