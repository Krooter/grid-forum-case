using Testcontainers.PostgreSql;
using Xunit;

namespace Forum.Testing;

/// <summary>
/// A real PostgreSQL for a service's tests, started once per test assembly by Testcontainers. It
/// starts empty: the service under test applies its own EF Core migrations when it starts, as it
/// does in Docker (D-20). The rules under test are unique indexes and row locks, so a fake won't do.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}
