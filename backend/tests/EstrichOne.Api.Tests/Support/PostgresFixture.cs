using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(EstrichOne.Api.Tests.Support.PostgresFixture))]

namespace EstrichOne.Api.Tests.Support;

/// <summary>
/// Eine PostgreSQL-Instanz für den gesamten Testlauf (ADR 0010). Jede Testklasse erhält eine eigene, leere
/// Datenbank, damit Tests sich nicht gegenseitig beeinflussen. Migriert wird nur einmal in eine Vorlage; jede Testklasse
/// erhält eine Kopie davon (CREATE DATABASE ... TEMPLATE), statt alle Migrationen erneut auszuführen.
/// Mit <c>ESTRICHONE_TEST_DATABASE</c> (Verbindungszeichenfolge mit Recht CREATEDB) läuft es ohne Docker.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _adminConnectionString = string.Empty;
    private readonly SemaphoreSlim _templateLock = new(1, 1);
    private string? _templateName;

    public async ValueTask InitializeAsync()
    {
        var external = Environment.GetEnvironmentVariable("ESTRICHONE_TEST_DATABASE");
        if (!string.IsNullOrWhiteSpace(external))
        {
            _adminConnectionString = external;
            return;
        }

        // Jede Testklasse hat eine eigene Datenbank mit eigenem Verbindungspool; parallel braucht das mehr als 100 Verbindungen.
        _container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithCommand("-c", "max_connections=500", "-c", "fsync=off", "-c", "synchronous_commit=off")
            .Build();
        await _container.StartAsync();
        _adminConnectionString = _container.GetConnectionString();
    }

    /// <summary>Leere Datenbank ohne Schema (für Tests einzelner Migrationen).</summary>
    public Task<string> CreateDatabaseAsync() => CreateDatabaseAsync(template: null);

    /// <summary>Datenbank mit vollständigem Schema als Kopie der einmal migrierten Vorlage.</summary>
    public async Task<string> CreateMigratedDatabaseAsync() => await CreateDatabaseAsync(await EnsureTemplateAsync());

    private async Task<string> EnsureTemplateAsync()
    {
        if (_templateName is not null)
        {
            return _templateName;
        }

        await _templateLock.WaitAsync();
        try
        {
            if (_templateName is not null)
            {
                return _templateName;
            }

            var connectionString = await CreateDatabaseAsync(template: null);
            var options = new DbContextOptionsBuilder<EstrichOneDbContext>();
            PersistenceServiceCollectionExtensions.Configure(options, connectionString);
            await using (var db = new EstrichOneDbContext(options.Options))
            {
                await db.Database.MigrateAsync();
            }

            // Eine Vorlage darf beim Kopieren keine offenen Verbindungen haben.
            await using (var connection = new NpgsqlConnection(connectionString))
            {
                NpgsqlConnection.ClearPool(connection);
            }

            _templateName = new NpgsqlConnectionStringBuilder(connectionString).Database;
            return _templateName!;
        }
        finally
        {
            _templateLock.Release();
        }
    }

    private async Task<string> CreateDatabaseAsync(string? template)
    {
        var name = $"test_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(_adminConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = template is null
                ? $"CREATE DATABASE \"{name}\""
                : $"CREATE DATABASE \"{name}\" TEMPLATE \"{template}\"";
            await command.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_adminConnectionString)
        {
            Database = name,
            MaxPoolSize = 20,
            ConnectionIdleLifetime = 10,
        }.ConnectionString;
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}
