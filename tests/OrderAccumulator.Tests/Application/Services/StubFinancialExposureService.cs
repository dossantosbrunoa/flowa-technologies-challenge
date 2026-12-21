using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services;

namespace OrderAccumulator.Tests.Application.Services;

internal sealed class StubFinancialExposureService(
    Func<CancellationToken, Task<IReadOnlyList<FinancialExposureResult>>> list) : IFinancialExposureService
{
    public Task<IReadOnlyList<FinancialExposureResult>> ListAsync(CancellationToken cancellationToken) =>
        list(cancellationToken);
}
