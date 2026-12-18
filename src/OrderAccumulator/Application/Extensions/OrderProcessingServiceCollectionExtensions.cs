using OrderAccumulator.Application.Options;
using OrderAccumulator.Application.Services;

namespace OrderAccumulator.Application.Extensions;

public static class OrderProcessingServiceCollectionExtensions
{
    /// <summary>Registers order processing (provisional answers for now).</summary>
    public static IServiceCollection AddOrderProcessing(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ProvisionalOrderResponseOptions>()
            .Bind(configuration.GetSection(ProvisionalOrderResponseOptions.SectionName))
            .Validate(
                o => o.Outcome is null || Enum.IsDefined(o.Outcome.Value),
                "ProvisionalOrderResponse:Outcome must be Accepted or Rejected.")
            .ValidateOnStart();
        services.AddSingleton<IOrderProcessingService, OrderProcessingService>();

        return services;
    }
}
