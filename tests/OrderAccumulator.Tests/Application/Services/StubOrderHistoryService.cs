using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services;

namespace OrderAccumulator.Tests.Application.Services;

internal sealed class StubOrderHistoryService(
    Func<OrderFilter, CancellationToken, Task<OrderHistoryResult>> list) : IOrderHistoryService
{
    public Task<OrderHistoryResult> ListAsync(OrderFilter filter, CancellationToken cancellationToken) =>
        list(filter, cancellationToken);
}
