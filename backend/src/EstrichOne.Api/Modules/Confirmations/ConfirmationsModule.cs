using System.Threading.RateLimiting;
using EstrichOne.Api.Infrastructure.Modules;

namespace EstrichOne.Api.Modules.Confirmations;

/// <summary>
/// Bestätigungen per E-Mail (Sign and Confirm, docs/bestaetigungen.md): Das Büro sendet ein Dokument der Bauakte an Kunden oder
/// Beteiligte; diese bestätigen oder lehnen über einen persönlichen Link ab. Eingehende E-Mails werden nie ausgewertet.
/// Schaltbar über Einstellungen, Module (ab Werk aus).
/// </summary>
public sealed class ConfirmationsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ConfirmationService>();
        services.AddScoped<CustomerAccess.Exports.ICustomerPortalSource, ConfirmationPortalSource>();

        // Grenze je Adresse für die Seite hinter dem Link (zusätzlich zur Grenze im Reverse Proxy): Ein Link hat 256 Bit,
        // Raten ist aussichtslos; die Grenze bremst trotzdem jede automatisierte Suche und schützt den Mailversand (Code).
        var perMinute = Math.Max(1, configuration.GetValue("EstrichOne:Confirmations:RequestsPerMinutePerAddress", 30));
        services.AddRateLimiter(limiter => limiter.AddPolicy(PublicConfirmationEndpoints.RateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unbekannt",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        ConfirmationEndpoints.Map(api);
        PublicConfirmationEndpoints.Map(api);
    }
}
