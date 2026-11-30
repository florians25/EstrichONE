using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Hosting;

/// <summary>
/// Schutz für die Laufzeit der Testsuite: Jeder Test startet einen eigenen Host. Bleibt ein Host nach dem Test im
/// Speicher, wird jeder folgende Test langsamer (siehe <see cref="RateLimiterCleanup"/>).
/// </summary>
public sealed class TestHostCleanupTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Dispose_ReleasesEndpointRateLimiter()
    {
        var factory = await ApiFactory.CreateMigratedAsync(postgres);
        using (var client = factory.CreateClient())
        {
            using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
        }

        await factory.DisposeAsync();

        factory.ReleasedRateLimiters.ShouldBeGreaterThan(0,
            "RateLimitingMiddleware nicht gefunden oder ohne Begrenzer: RateLimiterCleanup an die ASP.NET-Core-Version anpassen.");
    }
}
