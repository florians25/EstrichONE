using System.Net;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Platform;

public sealed class HttpPipelineTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_WithDatabase_IsHealthy(string path)
    {
        using var response = await _client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UnknownRoute_WithoutLogin_RevealsNothing()
    {
        using var response = await _client.GetAsync(new Uri("/api/v1/gibt-es-nicht", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UnknownRoute_WhenLoggedIn_ReturnsProblemWithCodeAndTraceId()
    {
        await _factory.CreateUserAsync("m.huber");
        var tokens = await _client.LoginOkAsync("m.huber");

        using var response = await _client.WithToken(tokens.AccessToken)
            .GetAsync(new Uri("/api/v1/gibt-es-nicht", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.ReadProblemAsync();
        problem.Code.ShouldBe("NOT_FOUND");
        problem.TraceId.ShouldNotBeNullOrWhiteSpace();
        // Dieselbe Kennung als Kopfzeile (Web und Apps: „Details kopieren“, Suche im Server-Log).
        response.Headers.GetValues("X-Request-Id").ShouldBe([problem.TraceId]);
    }

    [Fact]
    public async Task Responses_CarrySecurityHeaders()
    {
        using var response = await _client.GetAsync(new Uri("/api/v1/server-info", UriKind.Relative), TestContext.Current.CancellationToken);

        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("X-Frame-Options").ShouldBe(["DENY"]);
        response.Headers.GetValues("Referrer-Policy").ShouldBe(["no-referrer"]);
        response.Headers.GetValues("X-Request-Id").Single().ShouldNotBeNullOrWhiteSpace();
    }
}
