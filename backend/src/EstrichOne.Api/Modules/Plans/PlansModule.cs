using EstrichOne.Api.Infrastructure.Modules;

namespace EstrichOne.Api.Modules.Plans;

/// <summary>
/// Digitale Baupläne: Maßstab, gemessene Flächen und Strecken sowie Markierungen zu einem Dokument der Bauakte (PDF oder Bild).
/// Das Dokument selbst bleibt unverändert. Schaltbar über Einstellungen, Module.
/// </summary>
public sealed class PlansModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder api) => PlanEndpoints.Map(api);
}
