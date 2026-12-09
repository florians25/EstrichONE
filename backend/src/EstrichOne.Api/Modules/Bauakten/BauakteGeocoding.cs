using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Bauakten;

public enum GeocodeOutcome
{
    Found,
    NotFound,

    /// <summary>Dienst nicht erreichbar, überlastet oder Antwort unbrauchbar: später erneut versuchen.</summary>
    Failed,
}

public sealed record GeocodeQuery(string? Street, string? PostalCode, string? City, string? Countries);

public sealed record GeocodeResult(GeocodeOutcome Outcome, double? Latitude = null, double? Longitude = null, string? Error = null,
    TimeSpan? RetryAfter = null)
{
    public static GeocodeResult NotFound { get; } = new(GeocodeOutcome.NotFound);

    public static GeocodeResult Failed(string error, TimeSpan? retryAfter = null) => new(GeocodeOutcome.Failed, Error: error, RetryAfter: retryAfter);
}

/// <summary>Anbieter der Standortermittlung (Adresse zu Koordinaten). Die Tests ersetzen ihn durch einen Platzhalter ohne Netz.</summary>
public interface IGeocoder
{
    Task<GeocodeResult> GeocodeAsync(string serviceUrl, GeocodeQuery query, CancellationToken cancellationToken);
}

/// <summary>
/// Nominatim-Schnittstelle (<c>/search</c>, strukturierte Suche), wie sie der öffentliche Dienst von OpenStreetMap und
/// selbst betriebene Nominatim-Server anbieten. Kennzeichnet sich mit einem eigenen User-Agent (Nutzungsrichtlinie).
/// </summary>
internal sealed class NominatimGeocoder(IHttpClientFactory http) : IGeocoder
{
    public const string HttpClientName = "geocoder";

    public async Task<GeocodeResult> GeocodeAsync(string serviceUrl, GeocodeQuery query, CancellationToken cancellationToken)
    {
        var parameters = new List<string> { "format=jsonv2", "limit=1", "addressdetails=0", "accept-language=de" };
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                parameters.Add($"{name}={Uri.EscapeDataString(value.Trim())}");
            }
        }

        Add("street", query.Street);
        Add("postalcode", query.PostalCode);
        Add("city", query.City);
        Add("countrycodes", query.Countries);
        var url = $"{serviceUrl.TrimEnd('/')}/search?{string.Join('&', parameters)}";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await http.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable || (int)response.StatusCode >= 500)
            {
                return GeocodeResult.Failed($"Kartendienst antwortet mit {(int)response.StatusCode}.", response.Headers.RetryAfter?.Delta);
            }

            if (!response.IsSuccessStatusCode)
            {
                return GeocodeResult.Failed($"Kartendienst antwortet mit {(int)response.StatusCode}.");
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            if (json.RootElement.ValueKind != JsonValueKind.Array)
            {
                return GeocodeResult.Failed("Unerwartete Antwort des Kartendienstes.");
            }

            foreach (var hit in json.RootElement.EnumerateArray())
            {
                if (Coordinate(hit, "lat") is { } lat && Coordinate(hit, "lon") is { } lon && lat is >= -90 and <= 90 && lon is >= -180 and <= 180)
                {
                    return new GeocodeResult(GeocodeOutcome.Found, Math.Round(lat, 6), Math.Round(lon, 6));
                }
            }

            return GeocodeResult.NotFound;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return GeocodeResult.Failed(exception is TaskCanceledException ? "Zeitüberschreitung beim Kartendienst." : exception.Message);
        }
    }

    private static double? Coordinate(JsonElement hit, string name)
    {
        if (!hit.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetDouble();
        }

        return value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }
}

/// <summary>Zwischenspeicher der Standortermittlung: gleiche Adressen fragen den Dienst nur einmal.</summary>
public sealed class GeocodeCacheEntry
{
    public const int MaxKeyLength = 700;

    public string Key { get; private set; } = string.Empty;
    public bool Found { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private GeocodeCacheEntry()
    {
    }

    public static GeocodeCacheEntry Create(string key, GeocodeResult result, DateTimeOffset now) => new()
    {
        Key = key, Found = result.Outcome == GeocodeOutcome.Found, Latitude = result.Latitude, Longitude = result.Longitude, CreatedAt = now,
    };

    public void Refresh(GeocodeResult result, DateTimeOffset now)
    {
        Found = result.Outcome == GeocodeOutcome.Found;
        Latitude = result.Latitude;
        Longitude = result.Longitude;
        CreatedAt = now;
    }
}

internal sealed class GeocodeCacheConfiguration : IEntityTypeConfiguration<GeocodeCacheEntry>
{
    public void Configure(EntityTypeBuilder<GeocodeCacheEntry> builder)
    {
        builder.ToTable("geocode_cache");
        builder.HasKey(entry => entry.Key);
        builder.Property(entry => entry.Key).HasMaxLength(GeocodeCacheEntry.MaxKeyLength);
        builder.HasIndex(entry => entry.CreatedAt);
    }
}

/// <summary>
/// Einmaliger Nachlauf (Migration Baustellenstandort): Vorhandene Standorte wurden bisher von Hand gesetzt und bleiben
/// unverändert. Bauakten mit Adresse ohne Standort werden vorgemerkt; <see cref="BauakteGeocodingJob"/> arbeitet sie mit der
/// Ratenbegrenzung des Dienstes ab. Version und Änderungsfeed ziehen mit, damit die Apps die Herkunft des Standorts kennen.
/// Wiederholbar: Ein zweiter Lauf ändert nur noch nicht vorgemerkte Bauakten.
/// </summary>
public static class BauakteLocationBackfill
{
    public const string Sql = """
        UPDATE bauakten SET location_source = 'Manual', version = version + 1
        WHERE latitude IS NOT NULL AND longitude IS NOT NULL AND location_source = 'None';
        UPDATE bauakten SET geocode_state = 'Pending', version = version + 1
        WHERE (latitude IS NULL OR longitude IS NULL) AND deleted_at IS NULL AND geocode_state = 'None'
          AND btrim(coalesce(street, '')) <> ''
          AND (btrim(coalesce(postal_code, '')) <> '' OR btrim(coalesce(city, '')) <> '');
        """;
}

/// <summary>Einstellungen des Servers (appsettings, Umgebungsvariablen) zur Standortermittlung.</summary>
public sealed class GeocodingOptions
{
    public const string Section = "EstrichOne:Geocoding";

    /// <summary>Hintergrundauftrag ausführen (Tests schalten ihn ab und lösen Durchläufe selbst aus).</summary>
    public bool Worker { get; set; } = true;

    /// <summary>Mindestabstand zwischen zwei Anfragen an den Dienst. Nominatim von OpenStreetMap erlaubt höchstens eine je Sekunde.</summary>
    public int MinIntervalMs { get; set; } = 1100;

    /// <summary>Höchstens so viele Bauakten je Durchlauf.</summary>
    public int BatchSize { get; set; } = 25;
}

/// <summary>
/// Standortermittlung mit Zwischenspeicher und Ratenbegrenzung (eine Anfrage nach der anderen, Mindestabstand), gemeinsam für den
/// Hintergrundauftrag und „Standort aus Adresse übernehmen“.
/// </summary>
public sealed class BauakteGeocoder(IGeocoder geocoder, IServiceScopeFactory scopes, TimeProvider clock,
    Microsoft.Extensions.Options.IOptions<GeocodingOptions> options) : IDisposable
{
    /// <summary>Gefundene Adressen bleiben lange gültig, unbekannte nur eine Woche (der Dienst lernt dazu).</summary>
    public static readonly TimeSpan FoundLifetime = TimeSpan.FromDays(180);
    public static readonly TimeSpan NotFoundLifetime = TimeSpan.FromDays(7);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _lastCall;

    public void Dispose() => _gate.Dispose();

    public static string CacheKey(MapSettings settings, string? street, string? postalCode, string? city)
    {
        var key = $"{settings.GeocoderUrl.ToLowerInvariant()}|{settings.GeocoderCountries}|{BauakteAddress.Key(street, postalCode, city)}";
        return key.Length > GeocodeCacheEntry.MaxKeyLength ? key[..GeocodeCacheEntry.MaxKeyLength] : key;
    }

    public async Task<GeocodeResult> LookupAsync(MapSettings settings, string? street, string? postalCode, string? city, CancellationToken cancellationToken)
    {
        var key = CacheKey(settings, street, postalCode, city);
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var cached = await db.Set<GeocodeCacheEntry>().AsNoTracking().SingleOrDefaultAsync(e => e.Key == key, cancellationToken);
            if (cached is not null && clock.GetUtcNow() - cached.CreatedAt < (cached.Found ? FoundLifetime : NotFoundLifetime))
            {
                return cached.Found ? new GeocodeResult(GeocodeOutcome.Found, cached.Latitude, cached.Longitude) : GeocodeResult.NotFound;
            }
        }

        GeocodeResult result;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var interval = TimeSpan.FromMilliseconds(Math.Max(0, options.Value.MinIntervalMs));
            var since = Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastCall));
            if (_lastCall != 0 && since < interval)
            {
                await Task.Delay(interval - since, cancellationToken);
            }

            result = await geocoder.GeocodeAsync(settings.GeocoderUrl, new GeocodeQuery(street, postalCode, city, settings.GeocoderCountries), cancellationToken);
            Interlocked.Exchange(ref _lastCall, Stopwatch.GetTimestamp());
        }
        finally
        {
            _gate.Release();
        }

        if (result.Outcome != GeocodeOutcome.Failed)
        {
            await StoreAsync(key, result, cancellationToken);
        }

        return result;
    }

    private async Task StoreAsync(string key, GeocodeResult result, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var now = clock.GetUtcNow();
        var entry = await db.Set<GeocodeCacheEntry>().SingleOrDefaultAsync(e => e.Key == key, cancellationToken);
        if (entry is null)
        {
            db.Add(GeocodeCacheEntry.Create(key, result, now));
        }
        else
        {
            entry.Refresh(result, now);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Gleichzeitig von einer zweiten Anfrage gespeichert: Der Zwischenspeicher ist nur eine Beschleunigung.
        }
    }
}

/// <summary>
/// Hintergrundauftrag: ermittelt den Standort neuer und geänderter Baustellenadressen, holt fehlgeschlagene Versuche mit
/// wachsender Wartezeit nach und arbeitet beim ersten Start den Bestand ab (Bauakten mit Adresse ohne Standort, von der
/// Migration vorgemerkt). Schreibt nur Standortfelder und erhöht die Version (Apps holen den Standort ab), ohne den
/// Änderungszeitpunkt zu verschieben (die Listen bleiben nach der letzten Bearbeitung sortiert).
/// </summary>
public sealed class BauakteGeocodingJob(IServiceScopeFactory scopes, BauakteGeocoder geocoder, TimeProvider clock,
    Microsoft.Extensions.Options.IOptions<GeocodingOptions> options, ILogger<BauakteGeocodingJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    /// <summary>Wartezeit nach dem n-ten Fehlversuch: 5 Minuten, verdoppelt, höchstens ein Tag.</summary>
    public static TimeSpan Backoff(int attempts) =>
        TimeSpan.FromMinutes(Math.Min(24 * 60, 5 * Math.Pow(2, Math.Clamp(attempts - 1, 0, 20))));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Worker)
        {
            return;
        }

        await Task.Delay(TimeSpan.FromSeconds(20), clock, stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Standortermittlung aus der Baustellenadresse fehlgeschlagen");
            }

            await Task.Delay(Interval, clock, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>Ein Durchlauf; liefert die Zahl der bearbeiteten Bauakten.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        MapSettings settings;
        using (var scope = scopes.CreateScope())
        {
            settings = (await scope.ServiceProvider.GetRequiredService<ISystemSettings>().GetAsync(cancellationToken)).Map;
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            if (!settings.GeocodingEnabled)
            {
                // Ausgeschaltet: offene Einträge kennzeichnen (Hinweis in den Clients); beim Einschalten werden sie nachgeholt.
                return await db.Set<Bauakte>()
                    .Where(b => b.GeocodeState == BauakteGeocodeState.Pending || b.GeocodeState == BauakteGeocodeState.Failed)
                    .ExecuteUpdateAsync(s => s.SetProperty(b => b.GeocodeState, BauakteGeocodeState.Disabled)
                        .SetProperty(b => b.GeocodeRetryAt, (DateTimeOffset?)null).SetProperty(b => b.Version, b => b.Version + 1), cancellationToken);
            }
        }

        var now = clock.GetUtcNow();
        List<Bauakte> due;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var open = BauaktePhases.Open.ToArray();
            due = await db.Set<Bauakte>().AsNoTracking()
                .Where(b => b.GeocodeState == BauakteGeocodeState.Pending || b.GeocodeState == BauakteGeocodeState.Disabled
                    || (b.GeocodeState == BauakteGeocodeState.Failed && (b.GeocodeRetryAt == null || b.GeocodeRetryAt <= now)))
                // Laufende Baustellen zuerst, dann die zuletzt bearbeiteten.
                .OrderBy(b => open.Contains(b.Phase) ? 0 : 1).ThenByDescending(b => b.UpdatedAt)
                .Take(Math.Clamp(options.Value.BatchSize, 1, 500))
                .ToListAsync(cancellationToken);
        }

        var done = 0;
        foreach (var bauakte in due)
        {
            if (!BauakteAddress.IsGeocodable(bauakte.Street, bauakte.PostalCode, bauakte.City))
            {
                bauakte.QueueGeocoding();
                await WriteAsync(bauakte, cancellationToken);
                continue;
            }

            var result = await geocoder.LookupAsync(settings, bauakte.Street, bauakte.PostalCode, bauakte.City, cancellationToken);
            switch (result.Outcome)
            {
                case GeocodeOutcome.Found:
                    bauakte.ApplyGeocodedLocation(result.Latitude!.Value, result.Longitude!.Value);
                    break;
                case GeocodeOutcome.NotFound:
                    bauakte.GeocodingNotFound();
                    break;
                default:
                    var wait = Backoff(bauakte.GeocodeAttempts + 1);
                    if (result.RetryAfter is { } retryAfter && retryAfter > wait)
                    {
                        wait = retryAfter;
                    }

                    bauakte.GeocodingFailed(clock.GetUtcNow() + wait);
                    break;
            }

            if (await WriteAsync(bauakte, cancellationToken))
            {
                done++;
            }

            if (result.Outcome == GeocodeOutcome.Failed)
            {
                // Dienst nicht erreichbar: den Rest dieses Durchlaufs nicht anfragen.
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Standortermittlung: Kartendienst nicht erreichbar ({Error}), neuer Versuch später", result.Error);
                }

                break;
            }
        }

        return done;
    }

    /// <summary>Nur die Standortfelder schreiben, wenn die Bauakte seit dem Lesen unverändert ist (sonst im nächsten Durchlauf).</summary>
    private async Task<bool> WriteAsync(Bauakte b, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var version = b.Version;
        return await db.Set<Bauakte>().Where(x => x.Id == b.Id && x.Version == version)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Latitude, b.Latitude)
                .SetProperty(x => x.Longitude, b.Longitude)
                .SetProperty(x => x.LocationSource, b.LocationSource)
                .SetProperty(x => x.GeocodeState, b.GeocodeState)
                .SetProperty(x => x.GeocodeAttempts, b.GeocodeAttempts)
                .SetProperty(x => x.GeocodeRetryAt, b.GeocodeRetryAt)
                .SetProperty(x => x.Version, version + 1), cancellationToken) == 1;
    }
}
