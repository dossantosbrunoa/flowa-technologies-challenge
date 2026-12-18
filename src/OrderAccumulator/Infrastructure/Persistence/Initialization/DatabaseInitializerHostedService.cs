using Microsoft.EntityFrameworkCore;
using OrderAccumulator.Infrastructure.Persistence.Contexts;

namespace OrderAccumulator.Infrastructure.Persistence.Initialization;

/// <summary>
/// Applies the pending migrations, which also create the initial exposures, before the next hosted
/// services start. A failure stops the host from starting. Applying migrations on start suits the
/// local execution of this project; it is not a general recommendation for production.
/// </summary>
public sealed class DatabaseInitializerHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<DatabaseInitializerHostedService> logger) : IHostedService
{
    private static readonly TimeSpan MigrationTimeout = TimeSpan.FromSeconds(60);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<OrderAccumulatorDbContext>().Database;
        database.SetCommandTimeout(MigrationTimeout);

        await database.MigrateAsync(cancellationToken);

        logger.LogInformation("Database ready: migrations applied");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
