using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Repositories;

/// <summary>Processed orders. Nothing is saved by the repository itself.</summary>
public interface IOrderRepository
{
    /// <summary>Finds the order by the identifier its sender gave it.</summary>
    Order? FindByClOrdId(Guid clOrdId);

    void Add(Order order);
}
