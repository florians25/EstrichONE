using System.Threading.RateLimiting;
using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Modules.Documentation.Exports;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>Anrufe und Anfragen im Büro, Umwandlung von Anfragen in Bauakten.</summary>
public sealed class CallsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<Contacts.Exports.ICustomerReferenceSource, CallCustomerReferences>();
        services.AddScoped<InquiryService>();
        services.AddScoped<InquiryBlocking>();
        services.AddScoped<CustomerAccess.Exports.ICustomerPortalSource, InquiryPortalSource>();
        services.AddScoped<IFileReadGrant, InquiryFileGrant>();

        // Webformular und Kundenportal sind ohne Anmeldung erreichbar: Aufrufe und Eingaben je Adresse begrenzen.
        var views = Math.Max(1, configuration.GetValue("EstrichOne:Inquiries:ViewsPerMinutePerAddress", 60));
        var sends = Math.Max(1, configuration.GetValue("EstrichOne:Inquiries:SubmissionsPerTenMinutesPerAddress", 20));
        services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(PublicInquiryEndpoints.ViewPolicy, http => RateLimitPartition.GetFixedWindowLimiter(Address(http),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = views, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            limiter.AddPolicy(PublicInquiryEndpoints.SendPolicy, http => RateLimitPartition.GetFixedWindowLimiter(Address(http),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = sends, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
        });
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        CallEndpoints.Map(api);
        InquiryEndpoints.Map(api);
        PublicInquiryEndpoints.Map(api);
    }

    private static string Address(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unbekannt";
}
