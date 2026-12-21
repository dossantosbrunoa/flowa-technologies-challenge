using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Domain.Exposures;

namespace OrderAccumulator.Application.Services;

/// <inheritdoc cref="IFinancialExposureService"/>
public sealed class FinancialExposureService(IFinancialExposureRepository exposures) : IFinancialExposureService
{
    public async Task<IReadOnlyList<FinancialExposureResult>> ListAsync(CancellationToken cancellationToken) =>
        (await exposures.ListAsync(cancellationToken))
            .Select(exposure => new FinancialExposureResult(
                exposure.Symbol, exposure.CurrentExposure, FinancialExposure.Limit, exposure.UtilizationPercentage))
            .ToArray();
}
