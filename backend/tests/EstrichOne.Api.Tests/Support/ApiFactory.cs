using EstrichOne.Api.Infrastructure.Hosting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace EstrichOne.Api.Tests.Support;

/// <summary>Startet die API im Speicher gegen eine eigene Testdatenbank.</summary>
public sealed class ApiFactory(string connectionString, IReadOnlyDictionary<string, string>? settings = null,
    Action<IServiceCollection>? configureServices = null)
    : WebApplicationFactory<Program>
{
    /// <summary>Steuerbare Uhr für Ablaufzeiten; startet bei der echten Zeit.</summary>
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    /// <summary>Standortermittlung ohne Netz (statt Nominatim).</summary>
    public FakeGeocoder Geocoder { get; } = new();

    /// <summary>Wetter ohne Netz (statt Bright Sky).</summary>
    public FakeWeather Weather { get; } = new();

    /// <summary>Eigene Dateiablage je Testinstanz.</summary>
    public string FilesRoot { get; } = Path.Combine(Path.GetTempPath(), "estrichone-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // Die bestehenden Tests des Verkaufs und des Belegeingangs laufen mit freigeschalteter Belegerstellung; Tests mit
        // Abrechnung in Lexware Office setzen den Schalter selbst auf „false“.
        builder.UseSetting("EstrichOne:Lexware:VoucherCreation", "true");
        // Ebenso laufen die bestehenden Tests mit den Status „Trocknung“ und „Belegreif“; die Tests mit vorerst deaktivierten Status
        // (Vorgabe auf dem Server) setzen den Schalter selbst auf „false“.
        builder.UseSetting("EstrichOne:Bauakten:DryingPhases", "true");
        // Ebenso mit dem Modul „Erstbegehung“ (ab Werk aus); die Tests der Vorgabe setzen den Schalter selbst auf „false“.
        builder.UseSetting("EstrichOne:Bauakten:InitialInspection", "true");
        // Standortermittlung: kein Hintergrundauftrag (er würde Versionen zwischen Lesen und Schreiben der Tests erhöhen) und kein
        // Netz; die Tests der Standortermittlung lösen Durchläufe selbst aus und steuern den Platzhalter (FakeGeocoder).
        builder.UseSetting("EstrichOne:Geocoding:Worker", "false");
        // Anlageprotokoll: kein Hintergrunddienst (er legte sonst nach Clock.Advance in fremden Tests Dateien ab); die Tests des
        // Anlageprotokolls lösen Durchläufe selbst aus (CreationProtocolJob.RunOnceAsync).
        builder.UseSetting("EstrichOne:CreationProtocol:Worker", "false");
        // Kalender: Erinnerungen laufen in Tests nur gezielt (RunOnceAsync).
        builder.UseSetting("EstrichOne:Calendar:ReminderWorker", "false");
        // Automatisierungen: Durchläufe lösen die Tests selbst aus (AutomationEngine.RunAsync).
        builder.UseSetting("EstrichOne:Automations:Worker", "false");
        builder.UseSetting("EstrichOne:Geocoding:MinIntervalMs", "0");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
            services.Replace(ServiceDescriptor.Singleton<EstrichOne.Api.Modules.Bauakten.IGeocoder>(Geocoder));
            services.Replace(ServiceDescriptor.Singleton<EstrichOne.Api.Modules.Weather.IWeatherProvider>(Weather));
            RemoveAuthorizationPolicyCache(services);
            services.AddScoped<IDataInitializer, TestRoleSeed>();
            configureServices?.Invoke(services);
        });
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("EstrichOne:ServerName", "Estrichbau Test GmbH");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        builder.UseSetting("EstrichOne:Files:RootPath", FilesRoot);
    }

    /// <summary>
    /// Laufzeit der Tests: Jeder Test startet einen eigenen Host, und jeder Host übersetzt alle rund 560 Minimal-API-Endpunkte
    /// (RequestDelegateFactory, Expression.Compile, JIT). Der interne Richtlinien-Cache der Autorisierung
    /// (<c>AuthorizationPolicyCache</c>) liest die Endpunkte über eine eigene Datenquelle und lässt sie dadurch beim Start ein
    /// zweites Mal vollständig übersetzen; das kostete je Test rund 3 Sekunden Rechenzeit. Der Cache ist eine reine
    /// Beschleunigung: Ohne ihn berechnet die AuthorizationMiddleware die Richtlinie je Anfrage, mit demselben Ergebnis.
    /// Nur in den Tests entfernt; der Produktivbetrieb startet einmal und behält ihn.
    /// </summary>
    private static void RemoveAuthorizationPolicyCache(IServiceCollection services)
    {
        foreach (var descriptor in services.Where(d => d.ServiceType.FullName == "Microsoft.AspNetCore.Authorization.Policy.AuthorizationPolicyCache").ToList())
        {
            services.Remove(descriptor);
        }
    }

    public static async Task<ApiFactory> CreateMigratedAsync(PostgresFixture postgres,
        IReadOnlyDictionary<string, string>? settings = null, Action<IServiceCollection>? configureServices = null)
    {
        var factory = new ApiFactory(await postgres.CreateMigratedDatabaseAsync(), settings, configureServices);
        await factory.MigrateAsync();
        return factory;
    }

    private bool _hostStarted;

    /// <summary>Anzahl der beim Aufräumen freigegebenen Ratenbegrenzer (für den Test der Aufräumlogik).</summary>
    internal int ReleasedRateLimiters { get; private set; }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        _hostStarted = true;
        return host;
    }

    public override async ValueTask DisposeAsync()
    {
        if (_hostStarted)
        {
            ReleasedRateLimiters = await RateLimiterCleanup.ReleaseAsync(Server);
        }

        await base.DisposeAsync();
        await using (var connection = new Npgsql.NpgsqlConnection(connectionString))
        {
            Npgsql.NpgsqlConnection.ClearPool(connection);
        }

        // Datenbank der Testklasse wieder entfernen – sonst wächst der Testlauf auf mehrere GB (Plattenplatz, CI).
        try
        {
            var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
            var database = builder.Database;
            builder.Database = "postgres";
            builder.Pooling = false;
            await using var admin = new Npgsql.NpgsqlConnection(builder.ConnectionString);
            await admin.OpenAsync();
            await using var command = admin.CreateCommand();
            command.CommandText = $"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)";
            await command.ExecuteNonQueryAsync();
        }
        catch (Npgsql.NpgsqlException)
        {
            // Aufräumen ist nur ein Zusatz.
        }

        if (Directory.Exists(FilesRoot))
        {
            Directory.Delete(FilesRoot, recursive: true);
        }
    }

    public async Task MigrateAsync()
    {
        var logger = Services.GetRequiredService<ILoggerFactory>().CreateLogger("Tests");
        await CommandLine.MigrateAsync(Services, logger, CancellationToken.None);
    }
}
