using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Platform;

public sealed class MigrationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Migrations_OnEmptyDatabase_LeaveNothingPending()
    {
        await using var factory = await ApiFactory.CreateMigratedAsync(postgres);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();

        (await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Model_HasNoChangesMissingAMigration()
    {
        await using var factory = new ApiFactory(await postgres.CreateDatabaseAsync());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();

        db.Database.HasPendingModelChanges().ShouldBeFalse(
            "Das Datenmodell wurde geändert, ohne eine Migration anzulegen: " +
            "dotnet ef migrations add <Name> --project src/EstrichOne.Api --output-dir Infrastructure/Persistence/Migrations");
    }
    /// <summary>
    /// Eine Pflichtspalte ohne Standardwert scheitert auf bestehenden Installationen, sobald die Tabelle
    /// Zeilen enthält (Update auf 1.0.72: calendar_events.external_attendees). Ab dieser Migration muss
    /// jede neue Pflichtspalte einer bestehenden Tabelle einen Standardwert haben.
    /// </summary>
    [Fact]
    public async Task AddedRequiredColumns_OnExistingTables_HaveADefault()
    {
        await using var factory = new ApiFactory(await postgres.CreateDatabaseAsync());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var assembly = db.GetService<IMigrationsAssembly>();
        var provider = db.Database.ProviderName!;

        var missing = new List<string>();
        foreach (var (id, type) in assembly.Migrations.Where(m => string.CompareOrdinal(m.Key, "20261214155845") >= 0))
        {
            var operations = assembly.CreateMigration(type, provider).UpOperations;
            var created = operations.OfType<CreateTableOperation>().Select(o => o.Name).ToHashSet();
            missing.AddRange(operations.OfType<AddColumnOperation>()
                .Where(o => !o.IsNullable && !created.Contains(o.Table)
                    && o.DefaultValue is null && o.DefaultValueSql is null && o.ComputedColumnSql is null)
                .Select(o => $"{id}: {o.Table}.{o.Name}"));
        }

        missing.ShouldBeEmpty();
    }
}
