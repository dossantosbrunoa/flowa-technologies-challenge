using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;

namespace OrderAccumulator.Tests.Application.Services.Interfaces;

internal sealed class StubFinancialExposureService(
    Func<CancellationToken, Task<IReadOnlyList<FinancialExposureResult>>> list) : IFinancialExposureService
{
    public Task<IReadOnlyList<FinancialExposureResult>> ListAsync(CancellationToken cancellationToken) =>
        list(cancellationToken);
}
