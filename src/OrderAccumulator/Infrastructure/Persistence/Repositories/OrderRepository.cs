using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Persistence.Contexts;

namespace OrderAccumulator.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IOrderRepository"/>
public sealed class OrderRepository(OrderAccumulatorDbContext context) : IOrderRepository
{
    public Order? FindByClOrdId(Guid clOrdId) =>
        context.Orders.SingleOrDefault(order => order.ClOrdId == clOrdId);

    public void Add(Order order) => context.Orders.Add(order);
}
