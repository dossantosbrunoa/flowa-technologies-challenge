using OrderAccumulator.Domain.Exposures;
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

    /// <summary>Creates an order accepted at the given moment.</summary>
    public static Order Accepted(
        DateTimeOffset processedAt,
        Symbol symbol = Symbol.PETR4,
        OrderSide side = OrderSide.Buy,
        int quantity = 100,
        decimal price = 35.50m)
    {
        var order = Create(symbol, side, quantity, price);
        new FinancialExposure(symbol, processedAt).Process(order, processedAt);
        return order;
    }

    /// <summary>
    /// Creates an order rejected at the given moment: an accepted order of the same side first takes the exposure
    /// within R$ 2.000 of the limit, so the total value must be greater than that.
    /// </summary>
    public static Order Rejected(
        DateTimeOffset processedAt,
        Symbol symbol = Symbol.PETR4,
        OrderSide side = OrderSide.Buy,
        int quantity = 100,
        decimal price = 35.50m)
    {
        var exposure = new FinancialExposure(symbol, processedAt);
        exposure.Process(Create(symbol, side, Order.MaxQuantity, Order.MaxPrice), processedAt);
        var order = Create(symbol, side, quantity, price);
        exposure.Process(order, processedAt);
        Assert.Equal(OrderStatus.Rejected, order.Status);
        return order;
    }
}
