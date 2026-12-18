using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderAccumulator.Infrastructure.Persistence.Contexts;
using Testcontainers.PostgreSql;

namespace OrderAccumulator.Tests.Infrastructure.Persistence;

/// <summary>One PostgreSQL container for the test run; each test uses its own database.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>Returns the connection string of a database that does not exist yet.</summary>
    public string NewDatabase() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = $"test_{Guid.NewGuid():N}",
            // Each test has its own database, so idle pooled connections would only accumulate.
            Pooling = false,
        }.ConnectionString;

    public async Task<string> NewMigratedDatabaseAsync()
    {
        var connectionString = NewDatabase();
        await using var context = CreateContext(connectionString);
        await context.Database.MigrateAsync();
        return connectionString;
    }

    public static OrderAccumulatorDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<OrderAccumulatorDbContext>().UseNpgsql(connectionString).Options);
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "Postgres";
}
