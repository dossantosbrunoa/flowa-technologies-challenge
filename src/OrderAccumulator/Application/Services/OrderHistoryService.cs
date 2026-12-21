using OrderAccumulator.Application.Queries;
using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Services;

/// <inheritdoc cref="IOrderHistoryService"/>
public sealed class OrderHistoryService(IOrderRepository orders) : IOrderHistoryService
{
    public async Task<OrderHistoryResult> ListAsync(OrderFilter filter, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(filter.Page, 1, nameof(filter));
        if (!OrderFilter.PageSizes.Contains(filter.PageSize))
            throw new ArgumentOutOfRangeException(nameof(filter), filter.PageSize, "Unsupported page size.");

        var page = await orders.ListPageAsync(filter, cancellationToken);
        var totalPages = (int)((page.TotalCount + (long)filter.PageSize - 1) / filter.PageSize);

        return new OrderHistoryResult(
            page.Orders.Select(ToResult).ToArray(), filter.Page, filter.PageSize, page.TotalCount, totalPages);
    }

    private static OrderHistoryItemResult ToResult(Order order) => new(
        order.ClOrdId,
        order.Symbol,
        order.Side,
        order.Quantity,
        order.Price,
        order.TotalValue,
        order.ExposureImpact,
        order.Status ?? throw new InvalidOperationException($"Order {order.Id} was saved without a decision."),
        order.RejectionReason,
        order.SubmittedAt,
        order.ProcessedAt ?? throw new InvalidOperationException($"Order {order.Id} was saved without a decision."));
}
