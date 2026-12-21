using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Repositories;

/// <summary>The orders of one page and how many orders match the filters in all pages.</summary>
public sealed record OrderPage(IReadOnlyList<Order> Orders, int TotalCount);
