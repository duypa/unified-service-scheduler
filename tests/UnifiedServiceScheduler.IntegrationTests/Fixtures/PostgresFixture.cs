using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using UnifiedServiceScheduler.Infrastructure;
using UnifiedServiceScheduler.Infrastructure.Persistence;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace UnifiedServiceScheduler.IntegrationTests.Fixtures;

/// <summary>One real PostgreSQL for the whole test run. Fails, rather than skips, when Docker is missing.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18").Build();
    private NpgsqlDataSource? _dataSource;

    /// <summary>A database with tables and no data. Tests share it, and each adds its own dealership.</summary>
    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _dataSource = NpgsqlDataSource.Create(ConnectionString);

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_dataSource is not null)
        {
            await _dataSource.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    public SchedulerDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<SchedulerDbContext>().UseNpgsql(ConnectionString).Options);

    /// <summary>Opens a connection for direct SQL, without EF Core or the API.</summary>
    public async Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken) =>
        await _dataSource!.OpenConnectionAsync(cancellationToken);

    /// <summary>A new, completely empty database, with the application's services connected to it.</summary>
    public async Task<ServiceProvider> CreateEmptyDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = $"empty_{Guid.NewGuid():N}";
        await using var command = _dataSource!.CreateCommand($"CREATE DATABASE {name}");
        await command.ExecuteNonQueryAsync(cancellationToken);

        var connectionString = new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name, Pooling = false };
        return new ServiceCollection().AddInfrastructure(connectionString.ConnectionString).BuildServiceProvider();
    }
}
