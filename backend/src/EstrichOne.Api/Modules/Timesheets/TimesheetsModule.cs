using EstrichOne.Api.Infrastructure.Modules;

namespace EstrichOne.Api.Modules.Timesheets;

/// <summary>
/// Stundenzettel (Einstellungen › Module „Stundenzettel“, braucht Personal): je Mitarbeiter und Monat im Aufbau der bisherigen
/// Excel, Ablauf Büro, Akkordpflege, Abschluss; PDF und Excel für den Steuerberater (docs/stundenzettel-rechenregeln.md).
/// </summary>
public sealed class TimesheetsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration) => services.AddScoped<TimesheetService>();

    public void MapEndpoints(IEndpointRouteBuilder api) => TimesheetEndpoints.Map(api);
}
