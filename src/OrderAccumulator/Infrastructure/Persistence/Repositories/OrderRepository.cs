using System.Data;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using OrderAccumulator.Application.Queries;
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

    public async Task<OrderPage> ListPageAsync(OrderFilter filter, CancellationToken cancellationToken)
    {
        var orders = context.Orders.AsNoTracking();
        if (filter.Symbol is { } symbol)
            orders = orders.Where(order => order.Symbol == symbol);
        if (filter.Side is { } side)
            orders = orders.Where(order => order.Side == side);
        if (filter.Status is { } status)
            orders = orders.Where(order => order.Status == status);

        // A read-only snapshot: the count and the page come from the same moment, without locking or waiting.
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        await context.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", cancellationToken);

        var totalCount = await orders.CountAsync(cancellationToken);
        var offset = (filter.Page - 1L) * filter.PageSize;
        var page = offset < totalCount
            ? await Sort(orders, filter).Skip((int)offset).Take(filter.PageSize).ToListAsync(cancellationToken)
            : [];

        await transaction.CommitAsync(cancellationToken);
        return new OrderPage(page, totalCount);
    }

    private static IQueryable<Order> Sort(IQueryable<Order> orders, OrderFilter filter) =>
        filter.SortBy switch
        {
            OrderSortField.ProcessedAt => Sort(orders, order => order.ProcessedAt, filter.SortDirection),
            OrderSortField.Quantity => Sort(orders, order => order.Quantity, filter.SortDirection),
            OrderSortField.Price => Sort(orders, order => order.Price, filter.SortDirection),
            // Order.TotalValue is not mapped, so the database computes the same product.
            OrderSortField.TotalValue => Sort(
                orders, order => OrderAccumulatorDbContext.TotalValue(order.Price, order.Quantity), filter.SortDirection),
            _ => throw new ArgumentOutOfRangeException(nameof(filter), filter.SortBy, "Unsupported sort field."),
        };

    // Ties are broken by Id, in the same direction, so that every order has one place in the list.
    private static IQueryable<Order> Sort<TKey>(
        IQueryable<Order> orders, Expression<Func<Order, TKey>> key, SortDirection direction) =>
        direction == SortDirection.Ascending
            ? orders.OrderBy(key).ThenBy(order => order.Id)
            : orders.OrderByDescending(key).ThenByDescending(order => order.Id);
}
