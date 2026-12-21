using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EstrichOne.Api.Tests.Access;

public sealed class StandardRolesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Migrate_CreatesStandardRoles_AndAdministratorHasEveryPermission()
    {
        await CommandLine.MigrateAsync(_factory.Services, NullLogger.Instance, CancellationToken.None);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var roles = await db.Set<Role>().Include(r => r.Permissions).ToListAsync(TestContext.Current.CancellationToken);

        // Administrator, Büro, Baustelle, IT-Administration, Akkordpflege, Subunternehmer (Portal); dazu die Testrolle „Kolonne (Test)“.
        roles.Where(r => r.IsSystem).Select(r => r.Id).ShouldBe(StandardRoles.Definitions.Select(d => d.Id), ignoreOrder: true);
        roles.Single(r => r.Id == StandardRoles.AdministratorId).Permissions.Select(p => p.Permission)
            .ShouldBe(Permissions.All.Select(p => p.Code), ignoreOrder: true);
        roles.ShouldAllBe(r => r.Permissions.All(p => Permissions.Exists(p.Permission)));
    }

    [Fact]
    public async Task MyPermissions_ReflectAssignedRole()
    {
        using var client = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);

        var permissions = await client.GetFromJsonAsync<List<string>>("/api/v1/access/me/permissions", TestContext.Current.CancellationToken);

        // Bauarbeiter: nur eingeplante Bauakten lesen, Tagesberichte (mit Fotos) und Materialanforderungen, eigene Einsätze, Chat.
        permissions.ShouldNotBeNull();
        permissions.ShouldBe(["bauakten.read", "diary.write", "files.upload", "materials.request", "planning.own", "chat.use", "devices.self_enroll"], ignoreOrder: true);
        permissions.ShouldNotContain(Permissions.BauaktenCreate);
        permissions.ShouldNotContain(Permissions.BauaktenEdit);
        permissions.ShouldNotContain(Permissions.BauaktenReadUnassigned);
        permissions.ShouldNotContain(Permissions.UsersManage);
    }

    [Fact]
    public async Task Migration_BaustellenRechte_RestrictsSiteWorker_KeepsOtherRoles()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var custom = Role.Create(Guid.CreateVersion7(), "Kolonne alt", "", false, ["bauakten.read", "bauakten.edit", "notes.write", "contacts.read"]);
        var allRead = Role.Create(Guid.CreateVersion7(), "Disposition alt", "", false, ["bauakten.read_all", "planning.manage"]);
        var none = Role.Create(Guid.CreateVersion7(), "Akkord alt", "", false, ["timesheets.piecework"]);
        db.AddRange(custom, allRead, none);
        await db.SaveChangesAsync(ct);
        // Alter Stand der Standardrolle „Baustelle“ (vor dieser Version).
        var site = StandardRoles.SiteWorkerId;
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO role_permissions (role_id, permission) VALUES ({site}, 'bauakten.create'), ({site}, 'notes.write'), ({site}, 'contacts.read') ON CONFLICT DO NOTHING", ct);

        await db.Database.ExecuteSqlRawAsync(EstrichOne.Api.Infrastructure.Persistence.Migrations.BaustellenRechte.UpSql, ct);
        await db.Database.ExecuteSqlRawAsync(EstrichOne.Api.Infrastructure.Persistence.Migrations.BaustellenRechte.UpSql, ct); // wiederholbar
        await db.Database.ExecuteSqlRawAsync(EstrichOne.Api.Infrastructure.Persistence.Migrations.BaustelleChat.UpSql, ct);
        await db.Database.ExecuteSqlRawAsync(EstrichOne.Api.Infrastructure.Persistence.Migrations.BaustelleChat.UpSql, ct); // wiederholbar

        async Task<HashSet<string>> Of(Guid id) =>
            (await db.Set<RoleGrant>().AsNoTracking().Where(g => g.RoleId == id).Select(g => g.Permission).ToListAsync(ct)).ToHashSet();
        // Eigene Rollen behalten ihr Verhalten: weiterhin alle Bauakten und Dokumente sehen.
        (await Of(custom.Id)).ShouldBe(["bauakten.read", "bauakten.edit", "notes.write", "contacts.read", "bauakten.read_unassigned", "documents.read"], ignoreOrder: true);
        (await Of(allRead.Id)).ShouldBe(["bauakten.read_all", "planning.manage", "bauakten.read_unassigned", "documents.read"], ignoreOrder: true);
        (await Of(none.Id)).ShouldBe(["timesheets.piecework"]);
        (await Of(StandardRoles.OfficeId)).ShouldContain("documents.read");
        // Standardrolle „Baustelle“: genau das Paket für Bauarbeiter (seit BaustelleChat mit „Chat nutzen“).
        (await Of(StandardRoles.SiteWorkerId)).ShouldBe(StandardRoles.BaustellePermissions, ignoreOrder: true);
    }

    [Fact]
    public async Task SetRoles_CannotRemoveLastAdministrator()
    {
        var admin = await _factory.CreateUserAsync("admin", roleIds: StandardRoles.AdministratorId);
        using var client = _factory.CreateClient().WithToken((await _factory.CreateClient().LoginOkAsync("admin")).AccessToken);

        using var response = await client.PutAsJsonAsync($"/api/v1/access/users/{admin.Id}/roles",
            new { roleIds = new[] { StandardRoles.OfficeId } }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Code.ShouldBe("LAST_ADMINISTRATOR");
    }

    [Fact]
    public async Task SetRoles_WithoutPermission_IsForbidden()
    {
        var other = await _factory.CreateUserAsync("kollege");
        using var client = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);

        using var response = await client.PutAsJsonAsync($"/api/v1/access/users/{other.Id}/roles",
            new { roleIds = new[] { StandardRoles.AdministratorId } }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.ReadProblemAsync()).Code.ShouldBe("PERMISSION_DENIED");
    }
}
