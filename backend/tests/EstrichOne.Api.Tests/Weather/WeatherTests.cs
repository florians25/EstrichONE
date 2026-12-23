using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Weather;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Weather;

/// <summary>Kleines Wetter der Apps: Standort der Baustelle, gerundete Koordinaten, Zwischenspeicher und Ausfälle.</summary>
public sealed class WeatherTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _office = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
    }

    public async ValueTask DisposeAsync()
    {
        _office.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<Guid> SiteAsync(double? latitude, double? longitude)
    {
        var response = await _office.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "EFH Ahornweg", city = "Landshut", latitude, longitude }, TestJson.Options, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!.Id;
    }

    [Fact]
    public async Task Today_UsesRoundedSiteLocation_AndCaches()
    {
        var now = _factory.Clock.GetUtcNow();
        _factory.Weather.Hours = [new WeatherHour(now, 3.6, "rain", 70)];
        var id = await SiteAsync(48.53721, 12.15218);

        var today = (await _office.GetFromJsonAsync<WeatherToday>($"/api/v1/weather/today?bauakteId={id}", TestJson.Options, Ct))!;

        today.ShouldSatisfyAllConditions(w => w.Condition.ShouldBe("rain"), w => w.Text.ShouldBe("Regen"), w => w.Temperature.ShouldBe(4),
            w => w.Place.ShouldBe("Landshut"));
        (await _office.GetAsync($"/api/v1/weather/today?bauakteId={id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _factory.Weather.Calls.ShouldBe([(48.54, 12.15)]);
    }

    [Fact]
    public async Task Today_WithoutLocationOrService_IsEmpty()
    {
        (await _office.GetAsync("/api/v1/weather/today", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _factory.Weather.Calls.ShouldBeEmpty();

        var id = await SiteAsync(48.5, 12.1);
        (await _office.GetAsync($"/api/v1/weather/today?bauakteId={id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public void Summary_TakesCurrentHour_AndWorkingDayRange()
    {
        var day = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.FromHours(1));
        var hours = Enumerable.Range(0, 24).Select(h => new WeatherHour(day.AddHours(h), h - 8, h == 10 ? "snow" : "cloudy", h == 3 ? 90 : h)).ToList();

        var today = WeatherForecasts.Summarize(hours, day.AddHours(10).AddMinutes(10), "Landshut", "Test")!;

        today.ShouldBe(new WeatherToday("snow", "Schnee", 2, -2, 10, 18, "Landshut", "Test"));
        WeatherForecasts.Summarize(hours, day.AddDays(3), null, "Test").ShouldBeNull();
    }

    [Fact]
    public void BrightSky_Answer_IsParsed_AndTolerant()
    {
        const string json = """{"weather":[{"timestamp":"2026-12-23T10:00:00+01:00","temperature":4.2,"icon":"cloudy","precipitation_probability":null},{"timestamp":null}],"sources":[]}""";
        var hours = BrightSkyProvider.Parse(JsonDocument.Parse(json).RootElement)!;
        hours.ShouldHaveSingleItem().ShouldBe(new WeatherHour(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.FromHours(1)), 4.2, "cloudy", null));
        BrightSkyProvider.Parse(JsonDocument.Parse("[]").RootElement).ShouldBeNull();
    }
}
