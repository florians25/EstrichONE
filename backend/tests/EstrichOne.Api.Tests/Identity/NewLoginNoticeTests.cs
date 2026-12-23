using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Identity.Passwords;
using EstrichOne.Api.Modules.Identity.Sessions;
using EstrichOne.Api.Modules.Notifications;
using EstrichOne.Api.Tests.Support;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Identity;

/// <summary>„Neue Anmeldung“: Hinweis an die Person selbst, wenn ihr Konto in einem unbekannten Browser oder Gerät angemeldet wird.</summary>
public sealed class NewLoginNoticeTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Firefox = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private ApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:Authentication:RequestsPerMinutePerAddress"] = "10000",
        });
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private HttpClient Browser(string agent)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", agent);
        return client;
    }

    private static async Task SignInAsync(HttpClient browser)
    {
        using var response = await browser.PostAsJsonAsync("/api/v1/auth/web/login", new { login = "buero", password = AuthClient.DefaultPassword }, Ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task<List<Notification>> NoticesAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<Notification>()
            .Where(n => n.Title == "Neue Anmeldung").ToListAsync(Ct);
    }

    [Fact]
    public async Task UnknownBrowser_InformsThePerson_KnownBrowserDoesNot()
    {
        using var office = Browser(Firefox);
        await SignInAsync(office);
        (await NoticesAsync()).ShouldBeEmpty("Die allererste Anmeldung eines Kontos ist kein Hinweis wert.");

        await SignInAsync(office);
        (await NoticesAsync()).ShouldBeEmpty("Derselbe Browser ist bekannt.");

        // Gleiche Kennung, aber ohne das geschützte Cookie: fremder Browser.
        using var stranger = Browser(Firefox);
        await SignInAsync(stranger);
        var notice = (await NoticesAsync()).ShouldHaveSingleItem();
        notice.Body.ShouldNotBeNull().ShouldContain("Firefox unter Windows");
        notice.Link.ShouldBe("/konto/sicherheit");
    }

    [Fact]
    public async Task SimultaneousLogins_OfTheSameAccount_AllSucceed()
    {
        var browsers = Enumerable.Range(0, 6).Select(_ => Browser(Firefox)).ToList();
        try
        {
            for (var round = 0; round < 5; round++)
            {
                await Task.WhenAll(browsers.Select(SignInAsync));
            }
        }
        finally
        {
            browsers.ForEach(b => b.Dispose());
        }
    }

    [Fact]
    public async Task FirstLoginAfterUpdate_WithEarlierSessionOfSameBrowser_IsNoFalseAlarm()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var user = await db.Set<EstrichOne.Api.Modules.Identity.Exports.User>().SingleAsync(u => u.UserName == "buero", Ct);
            user.RecordLogin(DateTimeOffset.UtcNow.AddDays(-1));
            var session = new Session(user.Id, ClientKind.Web, Firefox[..Math.Min(100, Firefox.Length)], DateTimeOffset.UtcNow.AddDays(-1), TimeSpan.FromDays(30));
            session.IssueAccessToken([1, 2, 3], DateTimeOffset.UtcNow);
            db.Add(session);
            await db.SaveChangesAsync(Ct);
        }

        using var same = Browser(Firefox);
        await SignInAsync(same);
        (await NoticesAsync()).ShouldBeEmpty();

        using var stranger = Browser(Firefox);
        await SignInAsync(stranger);
        (await NoticesAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task NewAppDevice_InformsThePerson()
    {
        using var client = _factory.CreateClient();
        await client.LoginOkAsync("buero", clientKind: "ios");
        await client.LoginOkAsync("buero", clientKind: "ios");
        (await NoticesAsync()).ShouldBeEmpty();
        await client.LoginOkAsync("buero", clientKind: "android");
        (await NoticesAsync()).ShouldHaveSingleItem().Body.ShouldNotBeNull().ShouldContain("Android-App");
    }

    [Fact]
    public void Cookie_RejectsForgedValues_AndKeepsTenAccounts()
    {
        var protection = new EphemeralDataProtectionProvider();
        KnownBrowsers.Read(protection, null).ShouldBeEmpty();
        KnownBrowsers.Read(protection, Guid.NewGuid().ToString()).ShouldBeEmpty();
        KnownBrowsers.Read(protection, KnownBrowsers.Write(new EphemeralDataProtectionProvider(), [], Guid.NewGuid())).ShouldBeEmpty();

        var ids = Enumerable.Range(0, 12).Select(_ => Guid.NewGuid()).ToList();
        IReadOnlyList<Guid> known = [];
        foreach (var id in ids)
        {
            known = KnownBrowsers.Read(protection, KnownBrowsers.Write(protection, known, id));
        }

        known.ShouldBe(ids.AsEnumerable().Reverse().Take(10));
    }

    [Theory]
    [InlineData(Firefox, "Firefox unter Windows")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15", "Safari unter iPhone")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0", "Chrome unter Windows")]
    public void Description_NamesBrowserAndSystem(string agent, string expected) =>
        ClientDescription.Of(ClientKind.Web, agent).ShouldEndWith(expected);
}
