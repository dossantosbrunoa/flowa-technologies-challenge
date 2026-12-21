using OrderAccumulator.Application.Services;

namespace OrderAccumulator.Application.Extensions;

public static class OrderHistoryServiceCollectionExtensions
{
    /// <summary>Registers the order history service. The persistence contracts must be registered separately.</summary>
    public static IServiceCollection AddOrderHistoryService(this IServiceCollection services) =>
        services.AddScoped<IOrderHistoryService, OrderHistoryService>();
}
