using Testcontainers.PostgreSql;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace UnifiedServiceScheduler.IntegrationTests.Fixtures;

/// <summary>One real PostgreSQL for the whole test run. Fails, rather than skips, when Docker is missing.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
