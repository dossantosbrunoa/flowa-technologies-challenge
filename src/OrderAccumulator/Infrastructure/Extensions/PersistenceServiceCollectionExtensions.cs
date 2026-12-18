using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Infrastructure.Options;
using OrderAccumulator.Infrastructure.Persistence.Contexts;
using OrderAccumulator.Infrastructure.Persistence.Initialization;
using OrderAccumulator.Infrastructure.Persistence.Repositories;

namespace OrderAccumulator.Infrastructure.Extensions;

public static class PersistenceServiceCollectionExtensions
{
    // An order waits on the FIX session thread, so a slow database must fail before long.
    private const int TimeoutSeconds = 5;

    /// <summary>
    /// Registers the PostgreSQL persistence and its initialization on start. Must be registered before
    /// the FIX acceptor, so that no order is received without an initialized database.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "Database:ConnectionString is required.")
            .ValidateOnStart();
        services.AddDbContext<OrderAccumulatorDbContext>((provider, options) =>
        {
            var database = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            var connectionString = new NpgsqlConnectionStringBuilder(database.ConnectionString)
            {
                Timeout = TimeoutSeconds,
                // Kerberos is not used, and the runtime image does not have its library.
                GssEncryptionMode = GssEncryptionMode.Disable,
            };
            // Also limits how long an order waits for the lock of its symbol.
            options.UseNpgsql(connectionString.ConnectionString, npgsql => npgsql.CommandTimeout(TimeoutSeconds));
        });
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IFinancialExposureRepository, FinancialExposureRepository>();
        services.AddHostedService<DatabaseInitializerHostedService>();

        return services;
    }
}
