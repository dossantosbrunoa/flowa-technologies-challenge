using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Repositories;

/// <summary>
/// Which processed orders to list and how: optional filters (null means any), the sort and the page, counted from 1.
/// </summary>
public sealed record OrderFilter(
    Symbol? Symbol = null,
    OrderSide? Side = null,
    OrderStatus? Status = null,
    OrderSortField SortBy = OrderSortField.ProcessedAt,
    SortDirection SortDirection = SortDirection.Descending,
    int Page = 1,
    int PageSize = OrderFilter.DefaultPageSize)
{
    public const int DefaultPageSize = 10;

    public static readonly IReadOnlyList<int> PageSizes = [10, 20, 50];
}
