using System.Net;
using EstrichOne.Api.Portal;
using EstrichOne.Api.Tests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace EstrichOne.Api.Tests.Calls;

/// <summary>Dieselben Prüfungen wie <see cref="InquiryFormTests"/>, aber über den Container „portal“, der nur mit der API spricht.</summary>
public sealed class InquiryFormPortalTests(PostgresFixture postgres) : InquiryFormTests(postgres)
{
    private WebApplication? _portal;

    protected override async Task<HttpClient> GuestAsync(ApiFactory factory)
    {
        _portal = CustomerPortal.Build([], b => b.WebHost.UseTestServer(), factory.Server.CreateHandler());
        await _portal.StartAsync(TestContext.Current.CancellationToken);
        return _portal.GetTestClient();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (_portal is not null)
        {
            await _portal.DisposeAsync();
        }
    }
}

/// <summary>Grenzen und Störungsverhalten des Kundenportals, ohne API.</summary>
public sealed class CustomerPortalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer(request));
    }

    private static async Task<WebApplication> StartAsync(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var app = CustomerPortal.Build([], b => b.WebHost.UseTestServer(), new Handler(answer));
        await app.StartAsync(Ct);
        return app;
    }

    [Fact]
    public async Task Reicht_nur_Kundenadressen_weiter_und_nie_Sitzungen()
    {
        HttpRequestMessage? seen = null;
        await using var app = await StartAsync(request =>
        {
            seen = request;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", null, "application/json") };
        });
        using var client = app.GetTestClient();

        foreach (var path in new[] { "/", "/api/v1/server-info", "/api/v1/bauakten", "/api/v1/auth/login" })
        {
            (await client.GetAsync(new Uri(path, UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        seen.ShouldBeNull();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/acceptances/abc?x=1");
        request.Headers.Add("Cookie", "sitzung=geheim");
        request.Headers.Add("Authorization", "Bearer geheim");
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        (await client.SendAsync(request, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        seen!.RequestUri!.PathAndQuery.ShouldBe("/api/v1/public/acceptances/abc?x=1");
        seen.Headers.Contains("Cookie").ShouldBeFalse();
        seen.Headers.Authorization.ShouldBeNull();
        seen.Headers.GetValues("X-Forwarded-For").ShouldBe(["203.0.113.7"]);
    }

    [Fact]
    public async Task Ohne_API_zeigt_es_Kunden_einen_Hinweis_und_Freigabeseiten_eine_Fehlermeldung()
    {
        await using var app = await StartAsync(_ => throw new HttpRequestException("weg"));
        using var client = app.GetTestClient();

        using var page = await client.GetAsync(new Uri("/api/v1/public/inquiries/forms/abc", UriKind.Relative), Ct);
        page.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        (await page.Content.ReadAsStringAsync(Ct)).ShouldContain("Technische Störung");

        using var link = await client.GetAsync(new Uri("/api/v1/public/confirmations/abc", UriKind.Relative), Ct);
        link.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        (await link.Content.ReadAsStringAsync(Ct)).ShouldContain("SERVER_UNAVAILABLE");
    }

    [Theory]
    [InlineData(false, "Technische Störung")]
    [InlineData(true, "Wartungsarbeiten")]
    public async Task Fehler_der_API_zeigen_Kunden_eine_Hinweisseite_statt_technischer_Antwort(bool planned, string title)
    {
        var status = Directory.CreateTempSubdirectory("portal-status");
        try
        {
            if (planned)
            {
                await File.WriteAllTextAsync(Path.Combine(status.FullName, "wartung.json"), "{}", Ct);
            }

            await using var app = CustomerPortal.Build([$"--EstrichOne:Portal:StatusPath={status.FullName}"], b => b.WebHost.UseTestServer(),
                new Handler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    Content = new StringContent("{\"code\":\"INTERNAL_ERROR\"}", null, "application/problem+json"),
                }));
            await app.StartAsync(Ct);
            using var client = app.GetTestClient();
            using var page = await client.GetAsync(new Uri("/api/v1/public/customer", UriKind.Relative), Ct);
            page.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
            page.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
            var html = await page.Content.ReadAsStringAsync(Ct);
            html.ShouldContain($"<h1>{title}</h1>");
            html.ShouldNotContain("INTERNAL_ERROR");
        }
        finally
        {
            status.Delete(recursive: true);
        }
    }
}
