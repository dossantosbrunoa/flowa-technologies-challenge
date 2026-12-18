namespace OrderAccumulator.Domain.Orders;

/// <summary>Financial decision on an order. Accepted is not an execution.</summary>
public enum OrderStatus
{
    Accepted,
    Rejected,
}
