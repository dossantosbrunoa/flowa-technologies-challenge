using OrderAccumulator.Application.Queries;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Repositories;

/// <summary>Processed orders. Nothing is saved by the repository itself.</summary>
public interface IOrderRepository
{
    /// <summary>Finds the order by the identifier its sender gave it.</summary>
    Order? FindByClOrdId(Guid clOrdId);

    void Add(Order order);

    /// <summary>
    /// Lists one page of processed orders, with the number of orders matching the filters, both read at the same
    /// moment. Ties are broken by the internal identifier, in the same direction, so pages never overlap. Does not
    /// lock nor wait for orders being processed. A page past the last one has no orders.
    /// </summary>
    Task<OrderPage> ListPageAsync(OrderFilter filter, CancellationToken cancellationToken);
}
