using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Modules.Contacts.Exports;

namespace EstrichOne.Api.Modules.CustomerMailings;

/// <summary>
/// Kundenmailings: Rundschreiben an ausgewählte Kunden mit Vorlagen, Einwilligungen und Versandstand. Der gemeinsame Postausgang aller
/// Kundenmails liegt im Modul E-Mail (CustomerOutbox). Schaltbar über Einstellungen, Module.
/// </summary>
public sealed class MailingsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration) => services.AddScoped<ICustomerReferenceSource, MailingCustomerReferences>();

    public void MapEndpoints(IEndpointRouteBuilder api) => MailingEndpoints.Map(api);
}
