using OrderAccumulator.Application.Services;
using OrderAccumulator.Application.Services.Interfaces;

namespace OrderAccumulator.Application.Extensions;

public static class FinancialExposureServiceCollectionExtensions
{
    /// <summary>Registers the financial exposure service. The persistence contracts must be registered separately.</summary>
    public static IServiceCollection AddFinancialExposureService(this IServiceCollection services) =>
        services.AddScoped<IFinancialExposureService, FinancialExposureService>();
}
