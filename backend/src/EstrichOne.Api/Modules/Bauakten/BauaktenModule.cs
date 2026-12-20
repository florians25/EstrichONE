using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Sync.Exports;

namespace EstrichOne.Api.Modules.Bauakten;

/// <summary>Bauakten, Bereiche, Räume, Estrichaufbau, Notizen, Nummernkreis.</summary>
public sealed class BauaktenModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, BauakteEditorInterceptor>();
        services.AddScoped<BauakteNumberGenerator>();
        services.AddScoped<IBauakteAccess, BauakteAccess>();
        services.AddScoped<IDataInitializer, ScreedTypeSeed>();
        services.AddScoped<BauakteProjectValidator>();
        services.AddScoped<IValueListUsage, BauakteValueListUsage>();
        services.AddScoped<IBauakteDataFill, BauakteDataFill>();
        services.AddScoped<IBauakteHistory, BauakteHistory>();
        services.AddScoped<IBauakteMailRecipients, BauakteMailRecipients>();
        services.AddScoped<BauakteCommands>();
        services.AddScoped<IBauakteHintSource, BauakteOwnHints>();
        services.AddScoped<IBauakteSummaries, BauakteSummaries>();
        services.AddScoped<IBauakteSiteConditions, BauakteSiteConditionsSource>();
        services.AddScoped<IBauakteFactory, BauakteFactory>();
        services.AddScoped<BauakteAutoStatus>();
        services.AddScoped<IBauakteAutoStatus>(sp => sp.GetRequiredService<BauakteAutoStatus>());
        services.AddScoped<IBauakteExternalStatus>(sp => sp.GetRequiredService<BauakteAutoStatus>());
        services.AddScoped<BauaktePhaseAvailability>();
        services.AddSingleton<BauakteAutoStartJob>();
        services.AddHostedService(sp => sp.GetRequiredService<BauakteAutoStartJob>());
        services.AddScoped<IBauakteRooms, BauakteRooms>();
        // Standort aus der Baustellenadresse (Nominatim-kompatibler Dienst aus den Einstellungen, Karte).
        services.Configure<GeocodingOptions>(configuration.GetSection(GeocodingOptions.Section));
        services.AddHttpClient(NominatimGeocoder.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EstrichONE-Server/1.0");
        });
        services.AddSingleton<IGeocoder, NominatimGeocoder>();
        services.AddSingleton<BauakteGeocoder>();
        services.AddSingleton<BauakteGeocodingJob>();
        services.AddHostedService(sp => sp.GetRequiredService<BauakteGeocodingJob>());
        services.AddScoped<IBauakteReportSource, BauakteReportSource>();
        services.AddScoped<ISyncOperationHandler, BauakteSync>();
        services.AddScoped<ISyncEntitySource, BauakteSource>();
        services.AddScoped<ISyncEntitySource, NoteSource>();
        services.AddScoped<ISyncEntitySource, ScreedTypeSource>();
        services.AddScoped<ISyncOperationHandler, RoomSync>();
        services.AddScoped<ISyncEntitySource, RoomSource>();
        services.AddScoped<ISyncEntitySource, BauaktePartySource>();
        services.AddScoped<ISyncOperationHandler, BauaktePartySync>();
        services.AddScoped<Contacts.Exports.ICustomerReferenceSource, BauakteCustomerReferences>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        BauakteEndpoints.Map(api);
        BauakteHistoryEndpoints.Map(api);
        OfficeEndpoints.Map(api);
        BauakteTeamEndpoints.Map(api);
        BauaktePartyEndpoints.Map(api);
        AddressLocateEndpoints.Map(api);
    }
}
