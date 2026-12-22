using EstrichOne.Api.Infrastructure.Modules;

namespace EstrichOne.Api.Modules.Automations;

/// <summary>
/// Automatisierungen: eigene Regeln aus Auslöser, Bedingung und Aktion. Ergänzt die festen Statuswechsel der Bauakte
/// (Einstellungen, Status und Statuswechsel). Ab Werk gibt es keine Regel; Kundenmails brauchen zusätzlich die Freigabe unter System, E-Mail.
/// </summary>
public sealed class AutomationsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<AutomationEngine>();
        // In Tests aus: Sie lösen Durchläufe selbst aus (AutomationEngine.RunAsync).
        if (configuration.GetValue("EstrichOne:Automations:Worker", true))
        {
            services.AddHostedService<AutomationWorker>();
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder api) => AutomationEndpoints.Map(api);
}
