using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Sync.Exports;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Kolonnen, Geräte, Abwesenheiten, Einsätze, Terminkalender, „Wer fährt wohin“, Personalstamm (docs/reengineering/02: Planung).</summary>
public sealed class PlanningModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<PlanningService>();
        services.AddScoped<CalendarService>();
        services.AddScoped<CalendarNotifications>();
        services.AddSingleton<CalendarHub>();
        services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, PlanningChangeInterceptor>();
        services.AddScoped<ISyncOperationHandler, CalendarSync>();
        services.AddOptions<CalendarOptions>().Bind(configuration.GetSection(CalendarOptions.SectionName));
        services.AddHttpClient(GoogleCalendarClient.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(60)).RemoveAllLoggers();
        services.AddScoped<GoogleCalendarClient>();
        services.AddScoped<GoogleCalendarSync>();
        services.AddHostedService<GoogleCalendarWorker>();
        services.AddHostedService<CalendarReminderJob>();
        services.AddScoped<HrService>();
        services.AddScoped<AbsenceWarningService>();
        services.AddSingleton<AbsenceWarningScanner>();
        services.AddHostedService(sp => sp.GetRequiredService<AbsenceWarningScanner>());
        services.AddScoped<DispatchService>();
        services.AddScoped<CockpitService>();
        services.AddScoped<StaffingService>();
        services.AddScoped<Exports.IVehicleDirectory, VehicleDirectory>();
        services.AddScoped<Exports.IBauakteAssignments, BauakteAssignments>();
        services.AddScoped<Exports.ITimesheetStaff, TimesheetStaff>();
        services.AddScoped<Exports.IStaffContactCards, StaffContactCards>();
        services.AddScoped<IFileReadGrant, EmployeeDocumentGrant>();
        services.AddScoped<IFileReadGrant, ResourceFileGrant>();
        services.AddScoped<IDataInitializer, CalendarSeed>();
        services.AddScoped<IBauakteHintSource, PlanningHints>();
        services.AddScoped<IBauakteVisibilitySource, PlanningVisibility>();
        services.AddScoped<IBauakteScheduleSource, PlanningSchedule>();
        services.AddScoped<Notifications.Exports.INotificationAudience, CrewAudience>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        PlanningEndpoints.Map(api);
        CalendarEndpoints.Map(api);
        DispatchEndpoints.Map(api);
        CockpitEndpoints.Map(api);
        StaffEndpoints.Map(api);
        HrEndpoints.Map(api);
    }
}
