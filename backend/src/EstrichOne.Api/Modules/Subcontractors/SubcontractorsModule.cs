using EstrichOne.Api.Infrastructure.Modules;

namespace EstrichOne.Api.Modules.Subcontractors;

/// <summary>
/// Subunternehmerportal (docs/subunternehmerportal.md): Subunternehmer mit eigenen Zugängen, Freigabe je Bauakte mit Zeitraum
/// und Bereichen, Portal im Web und in den Apps. Schaltbar über Einstellungen › Module (ab Werk aus).
/// </summary>
public sealed class SubcontractorsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<PortalScope>();
        services.AddScoped<PortalFeedback>();
        services.AddScoped<AccountActions>();
        services.AddScoped<PortalView>();
        services.AddScoped<PortalMail>();
        services.AddSingleton<PortalDigestJob>();
        services.AddHostedService(sp => sp.GetRequiredService<PortalDigestJob>());
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        SubcontractorEndpoints.Map(api);
        PortalEndpoints.Map(api);
    }
}
