using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Tests.Domain.Orders;

internal static class TestOrders
{
    public static readonly DateTimeOffset SubmittedAt = new(2026, 12, 17, 14, 30, 0, TimeSpan.Zero);

    /// <summary>Creates a valid order, with a new ClOrdID unless one is given.</summary>
    public static Order Create(
        Symbol symbol = Symbol.PETR4,
        OrderSide side = OrderSide.Buy,
        int quantity = 100,
        decimal price = 35.50m,
        Guid? clOrdId = null)
    {
        Assert.True(Order.TryCreate(
            clOrdId ?? Guid.NewGuid(), symbol, side, quantity, price, SubmittedAt, out var order, out var invalidReason),
            $"Invalid order: {invalidReason}");
        return order;
    }
}
