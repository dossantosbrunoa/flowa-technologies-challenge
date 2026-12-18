using Npgsql;
using Testcontainers.PostgreSql;

namespace FlowaChallenge.IntegrationTests;

/// <summary>One PostgreSQL container for the test class; each test uses its own database.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>Returns the connection string of a database that the OrderAccumulator will create.</summary>
    public string NewDatabase() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = $"test_{Guid.NewGuid():N}",
            Pooling = false,
        }.ConnectionString;
}
