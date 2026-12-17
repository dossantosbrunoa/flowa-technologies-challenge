using OrderGenerator.Application.Orders;

namespace OrderGenerator.Infrastructure.Simulation;

public static class SimulationServiceCollectionExtensions
{
    /// <summary>Registers the simulated order submission gateway and its <c>OrderSimulation</c> options.</summary>
    public static IServiceCollection AddSimulatedOrderGateway(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OrderSimulationOptions>(configuration.GetSection(OrderSimulationOptions.SectionName));
        services.AddSingleton<IOrderSubmissionGateway, SimulatedOrderSubmissionGateway>();

        return services;
    }
}
