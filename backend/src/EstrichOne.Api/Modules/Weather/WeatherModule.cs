using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Weather;

/// <summary>
/// Wetter von heute für die Startseite der Apps. <paramref name="Condition"/>: sunny, partlyCloudy, cloudy, fog, rain, snow, thunderstorm, wind.
/// </summary>
public sealed record WeatherToday(string Condition, string Text, int Temperature, int? Low, int? High, int? RainChance, string? Place, string Source);

/// <summary>Eine Stunde der Vorhersage.</summary>
public sealed record WeatherHour(DateTimeOffset At, double? Temperature, string? Icon, double? RainChance);

/// <summary>Anbieter der Vorhersage. Die Tests ersetzen ihn durch einen Platzhalter ohne Netz.</summary>
public interface IWeatherProvider
{
    string Source { get; }

    /// <summary>Stunden des Tages (Europe/Berlin); <c>null</c>: Dienst nicht erreichbar oder Antwort unbrauchbar.</summary>
    Task<IReadOnlyList<WeatherHour>?> GetDayAsync(double latitude, double longitude, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>Bright Sky: freie Schnittstelle zu den offenen Daten des Deutschen Wetterdienstes, ohne Konto und Schlüssel.</summary>
internal sealed class BrightSkyProvider(IHttpClientFactory http) : IWeatherProvider
{
    public const string HttpClientName = "weather";

    public string Source => "Deutscher Wetterdienst";

    public async Task<IReadOnlyList<WeatherHour>?> GetDayAsync(double latitude, double longitude, DateOnly day, CancellationToken cancellationToken)
    {
        var url = string.Create(CultureInfo.InvariantCulture,
            $"weather?lat={latitude:0.00}&lon={longitude:0.00}&date={day:yyyy-MM-dd}&last_date={day.AddDays(1):yyyy-MM-dd}&tz=Europe/Berlin");
        try
        {
            using var response = await http.CreateClient(HttpClientName).GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            return Parse(json.RootElement);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    internal static IReadOnlyList<WeatherHour>? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("weather", out var hours) || hours.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var list = new List<WeatherHour>();
        foreach (var hour in hours.EnumerateArray())
        {
            if (hour.ValueKind == JsonValueKind.Object && hour.TryGetProperty("timestamp", out var at) && at.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var stamp))
            {
                list.Add(new WeatherHour(stamp, Number(hour, "temperature"),
                    hour.TryGetProperty("icon", out var icon) && icon.ValueKind == JsonValueKind.String ? icon.GetString() : null,
                    Number(hour, "precipitation_probability")));
            }
        }

        return list;
    }

    private static double? Number(JsonElement hour, string name) =>
        hour.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
}

/// <summary>Vorhersage je Ort (auf zwei Nachkommastellen, etwa 1 km) für 30 Minuten im Speicher; Ausfälle für 5 Minuten.</summary>
public sealed class WeatherForecasts(IWeatherProvider provider, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan FailureLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private readonly ConcurrentDictionary<(double, double, DateOnly), (DateTimeOffset Until, IReadOnlyList<WeatherHour>? Hours)> _cache = new();

    public async Task<WeatherToday?> TodayAsync(double latitude, double longitude, string? place, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);
        var key = (Math.Round(latitude, 2), Math.Round(longitude, 2), day);
        if (!_cache.TryGetValue(key, out var entry) || entry.Until <= now)
        {
            foreach (var old in _cache.Where(e => e.Value.Until <= now).Select(e => e.Key).ToList())
            {
                _cache.TryRemove(old, out _);
            }

            var hours = await provider.GetDayAsync(key.Item1, key.Item2, day, cancellationToken);
            entry = (now + (hours is null ? FailureLifetime : Lifetime), hours);
            _cache[key] = entry;
        }

        return entry.Hours is null ? null : Summarize(entry.Hours, now, place, provider.Source);
    }

    /// <summary>Jetzt aus der laufenden Stunde; Spanne und Regen aus der Arbeitszeit von 6 bis 18 Uhr.</summary>
    internal static WeatherToday? Summarize(IReadOnlyList<WeatherHour> hours, DateTimeOffset now, string? place, string source)
    {
        var current = hours.Where(h => h.Temperature is not null).MinBy(h => Math.Abs((h.At - now).TotalMinutes));
        if (current is null || Math.Abs((current.At - now).TotalHours) > 3)
        {
            return null;
        }

        var today = TimeZoneInfo.ConvertTime(now, Zone).Date;
        var work = hours.Where(h => TimeZoneInfo.ConvertTime(h.At, Zone) is var at && at.Date == today && at.Hour is >= 6 and <= 18).ToList();
        var (condition, text) = Describe(current.Icon);
        return new WeatherToday(condition, text, Round(current.Temperature)!.Value, Round(work.Min(h => h.Temperature)), Round(work.Max(h => h.Temperature)),
            Round(work.Max(h => h.RainChance)), place, source);
    }

    private static int? Round(double? value) => value is { } v ? (int)Math.Round(v, MidpointRounding.AwayFromZero) : null;

    private static (string Condition, string Text) Describe(string? icon) => icon switch
    {
        "clear-day" or "clear-night" => ("sunny", "Klar"),
        "partly-cloudy-day" or "partly-cloudy-night" => ("partlyCloudy", "Teils bewölkt"),
        "fog" => ("fog", "Nebel"),
        "wind" => ("wind", "Windig"),
        "rain" => ("rain", "Regen"),
        "sleet" => ("snow", "Schneeregen"),
        "snow" => ("snow", "Schnee"),
        "hail" => ("rain", "Hagel"),
        "thunderstorm" => ("thunderstorm", "Gewitter"),
        _ => ("cloudy", "Bewölkt"),
    };
}

/// <summary>
/// Kleines Wetter auf der Startseite der Apps. Der Server fragt den Dienst mit gerundeten Koordinaten der Baustelle bzw. des Lagers ab; Namen,
/// Adressen und Geräte erfährt der Dienst nicht. Abschaltbar in den Einstellungen (Darstellung und Karte).
/// </summary>
public sealed class WeatherModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(BrightSkyProvider.HttpClientName, client =>
        {
            client.BaseAddress = new Uri((configuration["EstrichOne:Weather:ServiceUrl"] ?? "https://api.brightsky.dev").TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(8);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EstrichONE-Server/1.0");
        });
        services.AddSingleton<IWeatherProvider, BrightSkyProvider>();
        services.AddSingleton<WeatherForecasts>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api) =>
        api.MapGet("/weather/today", TodayAsync).WithTags("Wetter").WithName("GetWeatherToday")
            .WithSummary("Wetter von heute an der Baustelle (bauakteId) bzw. am Lager; 204, wenn ausgeschaltet, ohne Standort oder nicht verfügbar")
            .RequirePermission(Permissions.BauaktenRead);

    private static async Task<Results<Ok<WeatherToday>, NoContent>> TodayAsync([FromQuery] Guid? bauakteId, EstrichOneDbContext db, IBauakteAccess access,
        IWarehouses warehouses, ISystemSettings settings, WeatherForecasts forecasts, CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).Map.WeatherEnabled)
        {
            return TypedResults.NoContent();
        }

        double? latitude = null, longitude = null;
        string? place = null;
        if (bauakteId is { } id)
        {
            var site = await (await access.VisibleAsync(db.Set<Bauakte>().AsNoTracking(), cancellationToken)).Where(b => b.Id == id)
                .Select(b => new { b.Latitude, b.Longitude, b.City }).SingleOrDefaultAsync(cancellationToken);
            (latitude, longitude, place) = (site?.Latitude, site?.Longitude, site?.City);
        }

        if (latitude is null || longitude is null)
        {
            var warehouse = await warehouses.GetAsync(cancellationToken);
            (latitude, longitude, place) = (warehouse.Latitude, warehouse.Longitude, warehouse.City);
        }

        return latitude is { } lat && longitude is { } lon && await forecasts.TodayAsync(lat, lon, place, cancellationToken) is { } today
            ? TypedResults.Ok(today) : TypedResults.NoContent();
    }
}
