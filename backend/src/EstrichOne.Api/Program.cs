using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Http;
using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.AppUpdates;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Identity.Sessions;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Portal;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;
using Serilog.Formatting.Compact;

if (CommandLine.TryGetCommand(args, out var command) && command == "healthcheck")
{
    return await CommandLine.HealthCheckAsync();
}

if (command == "portal")
{
    // Eigener Container für Kunden: ohne Datenbank, Dateien und Schlüssel, nur über die API (deploy/compose.yml, Dienst „portal“).
    await CustomerPortal.Build([]).RunAsync();
    return 0;
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, logger) =>
{
    logger.ReadFrom.Configuration(builder.Configuration).Enrich.FromLogContext();
    if (builder.Environment.IsDevelopment())
    {
        logger.WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture);
    }
    else
    {
        logger.WriteTo.Console(new RenderedCompactJsonFormatter());
    }
});

builder.Services.AddOptions<EstrichOneOptions>().Bind(builder.Configuration.GetSection(EstrichOneOptions.SectionName));
var options = builder.Configuration.GetSection(EstrichOneOptions.SectionName).Get<EstrichOneOptions>() ?? new();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(json =>
{
    // Zahlen nur als JSON-Zahlen, Aufzählungen als Text – eindeutige Schemas für die generierten Clients.
    json.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict;
    json.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
});
builder.Services.AddValidation();
builder.Services.AddEstrichOneProblemDetails();
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddDbContextCheck<EstrichOneDbContext>("database", tags: ["ready"]);
builder.Services.AddEstrichOneOpenApi();
builder.Services.AddEstrichOneDataProtection(builder.Configuration);
builder.Services.AddModules(builder.Configuration);

if (options.TrustForwardedHeaders)
{
    // Nur private Netze (Caddy im Docker-Netz, NPM im LAN) und EstrichOne:TrustedProxies dürfen die Client-Adresse setzen.
    builder.Services.Configure<ForwardedHeadersOptions>(forwarded => ForwardedHeadersSetup.Configure(forwarded, options));
}

var app = builder.Build();

if (command.Length > 0)
{
    return await CommandLine.RunAsync(command, app);
}

if (options.MigrateOnStartup)
{
    await CommandLine.MigrateAsync(app.Services, app.Logger, app.Lifetime.ApplicationStopping);
}

if (options.TrustForwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
// Apps unter der Mindestversion: 426 CLIENT_UPDATE_REQUIRED statt fachlicher Antworten (docs/app-updates.md).
app.UseClientVersionGate();
app.UseAuthentication();
app.UseRateLimiter();
app.UsePasswordChangeGate();
// Portalkonten (Subunternehmer) erreichen nur Portal und eigenes Konto (403 PORTAL_ONLY), unabhängig von Rechten.
app.UsePortalFence();
app.UseAuthorization();
app.UseModuleGate();
app.UseSerilogRequestLogging(logging =>
{
    logging.GetLevel = (context, _, exception) =>
        exception is not null || context.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
        : context.Request.Path.StartsWithSegments("/health") ? Serilog.Events.LogEventLevel.Verbose
        : Serilog.Events.LogEventLevel.Information;
    // Öffentliche Abnahme-Links enthalten das Zugangstoken im Pfad – im Log nur maskiert.
    logging.GetMessageTemplateProperties = (context, path, elapsed, status) =>
    [
        new Serilog.Events.LogEventProperty("RequestMethod", new Serilog.Events.ScalarValue(context.Request.Method)),
        new Serilog.Events.LogEventProperty("RequestPath", new Serilog.Events.ScalarValue(LogRedaction.Path(path))),
        new Serilog.Events.LogEventProperty("StatusCode", new Serilog.Events.ScalarValue(status)),
        new Serilog.Events.LogEventProperty("Elapsed", new Serilog.Events.ScalarValue(elapsed)),
    ];
});

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

if (options.ExposeOpenApi)
{
    app.MapOpenApi("/api/openapi/{documentName}.json").AllowAnonymous();
}

app.MapModules();

await app.RunAsync();
return 0;

/// <summary>Einstiegspunkt; öffentlich für <c>WebApplicationFactory</c> in den Integrationstests.</summary>
public partial class Program;
