using OrderAccumulator.Application.Queries;
using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Tests.Application.Repositories;

/// <summary>Answers every listing with the given page and remembers the filters it received.</summary>
internal sealed class StubOrderRepository(OrderPage page) : IOrderRepository
{
    public List<OrderFilter> Received { get; } = [];

    public Order? FindByClOrdId(Guid clOrdId) => throw new InvalidOperationException("Listing orders must not read them one by one.");

    public void Add(Order order) => throw new InvalidOperationException("Listing orders must not change them.");

    public Task<OrderPage> ListPageAsync(OrderFilter filter, CancellationToken cancellationToken)
    {
        Received.Add(filter);
        return Task.FromResult(page);
    }
}
