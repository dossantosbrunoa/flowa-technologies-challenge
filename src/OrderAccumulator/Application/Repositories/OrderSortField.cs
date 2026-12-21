namespace OrderAccumulator.Application.Repositories;

/// <summary>Field the order list can be sorted by.</summary>
public enum OrderSortField
{
    ProcessedAt,
    Quantity,
    Price,
    TotalValue,
}
