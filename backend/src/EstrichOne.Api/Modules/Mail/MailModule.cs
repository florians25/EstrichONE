using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Modules.Mail.Exports;

namespace EstrichOne.Api.Modules.Mail;

/// <summary>
/// E-Mail-Konto (SMTP oder Microsoft 365 / Exchange Online), Vorlagen, Signatur, Versandprotokoll, Versand für andere Module
/// (<see cref="IMailService"/>) und an Kunden (<see cref="ICustomerMailSender"/>) mit zentraler Sperre für automatische Mails.
/// </summary>
public sealed class MailModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MailGraphOptions>(configuration.GetSection(MailGraphOptions.SectionName));
        services.AddHttpClient(GraphMailSender.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(120));
        services.AddSingleton<SmtpSender>();
        services.AddSingleton<GraphMailSender>();
        services.AddSingleton<MailDispatcher>();
        services.AddSingleton<MailSignal>();
        services.AddScoped<MailService>();
        services.AddScoped<IMailService>(provider => provider.GetRequiredService<MailService>());
        services.AddScoped<MailSignatureRenderer>();
        services.AddScoped<MailSenderResolver>();
        services.AddScoped<CustomerMailSender>();
        services.AddScoped<ICustomerMailSender>(provider => provider.GetRequiredService<CustomerMailSender>());
        services.AddHostedService<MailWorker>();
        services.AddScoped<Contacts.Exports.ICustomerReferenceSource, MailCustomerReferences>();

        // Bremse gegen Massenversand bzw. Missbrauch: je Benutzer 30 E-Mails an Kunden in 10 Minuten.
        services.Configure<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>(limiter =>
            limiter.AddPolicy(CustomerMailEndpoints.RateLimitPolicy, http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unbekannt",
                _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 })));
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        MailEndpoints.Map(api);
        MailLogEndpoints.Map(api);
        CustomerMailEndpoints.Map(api);
        CustomerOutboxEndpoints.Map(api);
    }
}
