using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Audit;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Access;

/// <summary>Automatische Sperre nach Fehlversuchen in der Benutzerverwaltung anzeigen und sofort aufheben.</summary>
public sealed class UserUnlockTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;
    private HttpClient _anonymous = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _admin = await _factory.CreateClientAsAsync("chef", StandardRoles.AdministratorId);
        _anonymous = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _anonymous.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task FailAsync(string login, int times)
    {
        for (var i = 0; i < times; i++)
        {
            using var _ = await _anonymous.LoginAsync(login, "Falsches-Passwort-1");
        }
    }

    private async Task<UserListItem> UserAsync(Guid id) =>
        (await _admin.GetFromJsonAsync<List<UserListItem>>("/api/v1/users", TestJson.Options, Ct))!.Single(u => u.Id == id);

    [Fact]
    public async Task LockedUser_IsListedWithReason_AndUnlockAllowsImmediateLogin()
    {
        var user = await _factory.CreateUserAsync("m.huber");
        await FailAsync("m.huber", 2);
        var counting = await UserAsync(user.Id);
        counting.FailedLoginCount.ShouldBe(2);
        counting.LockedUntil.ShouldBeNull();
        counting.LockReason.ShouldBeNull();

        // Auch Fehlversuche mit der E-Mail-Adresse zählen für dasselbe Konto.
        await FailAsync("m.huber@example.org", 3);
        var locked = await UserAsync(user.Id);
        locked.IsActive.ShouldBeTrue();
        locked.FailedLoginCount.ShouldBe(5);
        locked.LockedUntil.ShouldNotBeNull();
        locked.LockedUntil!.Value.ShouldBeGreaterThan(_factory.Clock.GetUtcNow());
        locked.LockedUntil!.Value.ShouldBeLessThanOrEqualTo(_factory.Clock.GetUtcNow() + TimeSpan.FromMinutes(15));
        locked.LockReason.ShouldNotBeNull();
        locked.LockReason!.ShouldContain("Fehlversuche");
        using (var blocked = await _anonymous.LoginAsync("m.huber"))
        {
            blocked.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        }

        using var unlock = await _admin.PostAsync(new Uri($"/api/v1/users/{user.Id}/unlock", UriKind.Relative), null, Ct);
        unlock.StatusCode.ShouldBe(HttpStatusCode.OK, await unlock.Content.ReadAsStringAsync(Ct));
        var unlocked = (await unlock.Content.ReadFromJsonAsync<UserListItem>(TestJson.Options, Ct))!;
        unlocked.LockedUntil.ShouldBeNull();
        unlocked.FailedLoginCount.ShouldBe(0);

        using (var login = await _anonymous.LoginAsync("m.huber"))
        {
            login.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var audit = (await _admin.GetFromJsonAsync<AuditLogPage>("/api/v1/audit?action=users.unlocked", TestJson.Options, Ct))!;
        var entry = audit.Items.ShouldHaveSingleItem();
        entry.EntityId.ShouldBe(user.Id.ToString());
        entry.Details["failedAttempts"].ShouldBe("5");
        entry.Details["lockedUntil"].ShouldNotBeNull();
    }

    [Fact]
    public async Task Lock_ExpiresAfterWindow_AndIsDistinctFromDeactivation()
    {
        var user = await _factory.CreateUserAsync("m.huber");
        using (var deactivated = await _admin.PostAsync(new Uri($"/api/v1/users/{user.Id}/deactivate", UriKind.Relative), null, Ct))
        {
            deactivated.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var inactive = await UserAsync(user.Id);
        inactive.IsActive.ShouldBeFalse();
        inactive.LockedUntil.ShouldBeNull();

        await FailAsync("m.huber", 5);
        (await UserAsync(user.Id)).LockedUntil.ShouldNotBeNull();

        _factory.Clock.Advance(TimeSpan.FromMinutes(16));
        _admin.WithToken((await _anonymous.LoginOkAsync("chef")).AccessToken);
        var expired = await UserAsync(user.Id);
        expired.LockedUntil.ShouldBeNull();
        expired.FailedLoginCount.ShouldBe(0);
        expired.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Unlock_RequiresUserAdministration_AndUnknownUserIsNotFound()
    {
        var user = await _factory.CreateUserAsync("m.huber");
        await FailAsync("m.huber", 5);
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);

        using (var denied = await office.PostAsync(new Uri($"/api/v1/users/{user.Id}/unlock", UriKind.Relative), null, Ct))
        {
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await UserAsync(user.Id)).LockedUntil.ShouldNotBeNull();
        using var missing = await _admin.PostAsync(new Uri($"/api/v1/users/{Guid.CreateVersion7()}/unlock", UriKind.Relative), null, Ct);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
