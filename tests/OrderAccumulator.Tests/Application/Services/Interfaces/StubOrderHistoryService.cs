using OrderAccumulator.Application.Queries;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;

namespace OrderAccumulator.Tests.Application.Services.Interfaces;

internal sealed class StubOrderHistoryService(
    Func<OrderFilter, CancellationToken, Task<OrderHistoryResult>> list) : IOrderHistoryService
{
    public Task<OrderHistoryResult> ListAsync(OrderFilter filter, CancellationToken cancellationToken) =>
        list(filter, cancellationToken);
}
