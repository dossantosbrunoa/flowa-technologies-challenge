using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderAccumulator.Application.Services;
using OrderAccumulator.Application.Services.Interfaces;

namespace OrderAccumulator.Application.Extensions;

public static class OrderProcessingServiceCollectionExtensions
{
    /// <summary>Registers order processing. The persistence contracts must be registered separately.</summary>
    public static IServiceCollection AddOrderProcessing(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IOrderProcessingService, OrderProcessingService>();

        return services;
    }
}
