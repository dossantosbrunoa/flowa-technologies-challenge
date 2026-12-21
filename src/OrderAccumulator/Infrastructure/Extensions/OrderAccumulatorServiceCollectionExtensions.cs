using OrderAccumulator.Application.Extensions;

namespace OrderAccumulator.Infrastructure.Extensions;

public static class OrderAccumulatorServiceCollectionExtensions
{
    /// <summary>
    /// Registers the whole application, except its HTTP API. Persistence comes before the FIX acceptor:
    /// hosted services start in order, and no order may arrive without an initialized database.
    /// </summary>
    public static IServiceCollection AddOrderAccumulator(
        this IServiceCollection services, IConfiguration configuration) =>
        services
            .AddOrderProcessing()
            .AddFinancialExposureService()
            .AddOrderHistoryService()
            .AddPersistence(configuration)
            .AddFixAcceptor(configuration);
}
