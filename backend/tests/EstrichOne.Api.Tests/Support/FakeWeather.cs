using EstrichOne.Api.Modules.Weather;

namespace EstrichOne.Api.Tests.Support;

/// <summary>Platzhalter der Wettervorhersage: liefert vorgegebene Stunden und merkt sich die abgefragten Koordinaten.</summary>
public sealed class FakeWeather : IWeatherProvider
{
    public string Source => "Test";

    public IReadOnlyList<WeatherHour>? Hours { get; set; }

    public List<(double Latitude, double Longitude)> Calls { get; } = [];

    public Task<IReadOnlyList<WeatherHour>?> GetDayAsync(double latitude, double longitude, DateOnly day, CancellationToken cancellationToken)
    {
        Calls.Add((latitude, longitude));
        return Task.FromResult(Hours);
    }
}
