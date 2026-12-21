namespace OrderAccumulator.Application.Queries;

/// <summary>Field the order list can be sorted by.</summary>
public enum OrderSortField
{
    ProcessedAt,
    Quantity,
    Price,
    TotalValue,
}
