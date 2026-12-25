using System.Threading.RateLimiting;
using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Modules.Contacts.Exports;

namespace EstrichOne.Api.Modules.CustomerAccess;

/// <summary>
/// Kundenportal mit Anmeldung (docs/kundenportal.md): eigene Zugänge für Kunden, Freigabe je Bauakte mit Terminen, Unterlagen, Fotos und
/// Nachrichten. Schaltbar über Einstellungen › Module (ab Werk aus).
/// </summary>
public sealed class CustomerAccessModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<CustomerAccessService>();
        services.AddHostedService<CustomerStatusJob>();
        services.AddScoped<ICustomerReferenceSource, CustomerAccessReferences>();

        // Ohne Anmeldung erreichbar: Aufrufe (mit Vorschaubildern) und Eingaben je Adresse begrenzen.
        var views = Math.Max(1, configuration.GetValue("EstrichOne:CustomerPortal:ViewsPerMinutePerAddress", 600));
        var sends = Math.Max(1, configuration.GetValue("EstrichOne:CustomerPortal:SubmissionsPerTenMinutesPerAddress", 30));
        services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(PublicCustomerEndpoints.ViewPolicy, http => RateLimitPartition.GetFixedWindowLimiter(Address(http),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = views, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            limiter.AddPolicy(PublicCustomerEndpoints.SendPolicy, http => RateLimitPartition.GetFixedWindowLimiter(Address(http),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = sends, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
        });
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        CustomerAccessEndpoints.Map(api);
        PublicCustomerEndpoints.Map(api);
    }

    private static string Address(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unbekannt";
}
