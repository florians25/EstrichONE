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
        services.AddHttpClient(CalendarUrlImport.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(sp => CalendarUrlImport.Handler(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CalendarOptions>>().Value))
            .RemoveAllLoggers();

        // Abonnement ohne Anmeldung: je IP-Adresse begrenzt (bremst das Raten von Adressen); Import über eine Adresse je Benutzer.
        var feedPerMinute = configuration.GetSection(CalendarOptions.SectionName).GetValue(nameof(CalendarOptions.FeedRequestsPerMinute), 30);
        services.Configure<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>(limiter =>
        {
            limiter.AddPolicy(FeedRateLimitPolicy, http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unbekannt",
                _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = feedPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            limiter.AddPolicy(ImportFetchRateLimitPolicy, http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unbekannt",
                _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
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
        services.AddScoped<IFileReadGrant, CalendarAttachmentGrant>();
        services.AddScoped<IDataInitializer, CalendarSeed>();
        services.AddScoped<IBauakteHintSource, PlanningHints>();
        services.AddScoped<IBauakteVisibilitySource, PlanningVisibility>();
        services.AddScoped<IBauakteScheduleSource, PlanningSchedule>();
        services.AddScoped<Notifications.Exports.INotificationAudience, CrewAudience>();
    }

    public const string FeedRateLimitPolicy = "calendar-feed";
    public const string ImportFetchRateLimitPolicy = "calendar-import-fetch";

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        PlanningEndpoints.Map(api);
        CalendarEndpoints.Map(api);
        DispatchEndpoints.Map(api);
        CockpitEndpoints.Map(api);
        InternalAreaEndpoints.Map(api);
        StandardPlanEndpoints.Map(api);
        StaffEndpoints.Map(api);
        HrEndpoints.Map(api);
    }
}
