namespace OrderAccumulator.Domain.Orders;

/// <summary>Why the received values do not form a valid order.</summary>
public enum InvalidOrderReason
{
    ClOrdId,
    Symbol,
    Side,
    Quantity,
    Price,
}
