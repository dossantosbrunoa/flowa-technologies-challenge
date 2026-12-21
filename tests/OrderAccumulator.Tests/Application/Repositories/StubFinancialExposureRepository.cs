using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Tests.Application.Repositories;

internal sealed class StubFinancialExposureRepository(params FinancialExposure[] exposures) : IFinancialExposureRepository
{
    public FinancialExposure GetForUpdate(Symbol symbol) =>
        throw new InvalidOperationException("Listing exposures must not lock them.");

    public Task<IReadOnlyList<FinancialExposure>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FinancialExposure>>(exposures);
}
