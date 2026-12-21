using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Tests.Domain.Orders;

namespace OrderAccumulator.Tests.Domain.Exposures;

public class FinancialExposureTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ProcessedAt = new(2026, 12, 17, 14, 30, 1, TimeSpan.Zero);

    private readonly FinancialExposure _exposure = new(Symbol.PETR4, CreatedAt);

    [Fact]
    public void GivenNewExposure_WhenRead_ThenItIsZero()
    {
        Assert.Equal(Symbol.PETR4, _exposure.Symbol);
        Assert.Equal(0m, _exposure.CurrentExposure);
        Assert.Equal(CreatedAt, _exposure.UpdatedAt);
    }

    [Theory]
    [InlineData(OrderSide.Buy, 3550.00)]
    [InlineData(OrderSide.Sell, -3550.00)]
    public void GivenNoExposure_WhenProcessingOrder_ThenItIsAcceptedAndCountedInFull(OrderSide side, decimal expected)
    {
        var order = Process(side, 100, 35.50m);

        Assert.Equal(OrderStatus.Accepted, order.Status);
        Assert.Null(order.RejectionReason);
        Assert.Equal(ProcessedAt, order.ProcessedAt);
        Assert.Equal(expected, _exposure.CurrentExposure);
        Assert.Equal(ProcessedAt, _exposure.UpdatedAt);
    }

    [Fact]
    public void GivenSeveralOrders_WhenProcessing_ThenExposureCrossesZeroInBothDirections()
    {
        Process(OrderSide.Buy, 100, 10m);
        Assert.Equal(1_000m, _exposure.CurrentExposure);

        Process(OrderSide.Sell, 150, 10m);
        Assert.Equal(-500m, _exposure.CurrentExposure);

        Process(OrderSide.Buy, 70, 10.01m);
        Assert.Equal(200.70m, _exposure.CurrentExposure);
    }

    [Theory]
    [InlineData(OrderSide.Buy, 100_000_000)]
    [InlineData(OrderSide.Sell, -100_000_000)]
    public void GivenOrdersReachingTheExactLimit_WhenProcessing_ThenAllAreAccepted(OrderSide side, decimal expected)
    {
        ReachLimit(side);

        Assert.Equal(expected, _exposure.CurrentExposure);
    }

    [Theory]
    [InlineData(OrderSide.Buy)]
    [InlineData(OrderSide.Sell)]
    public void GivenExactLimit_WhenExceededByOneCent_ThenOrderIsRejectedAndExposureIsPreserved(OrderSide side)
    {
        ReachLimit(side);
        var before = _exposure.CurrentExposure;
        var later = ProcessedAt.AddMinutes(1);
        var order = TestOrders.Create(side: side, quantity: 1, price: 0.01m);

        _exposure.Process(order, later);

        Assert.Equal(OrderStatus.Rejected, order.Status);
        Assert.Equal(RejectionReason.ExposureLimitExceeded, order.RejectionReason);
        Assert.Equal(later, order.ProcessedAt);
        Assert.Equal(before, _exposure.CurrentExposure);
        Assert.Equal(ProcessedAt, _exposure.UpdatedAt);
    }

    [Theory]
    [InlineData(OrderSide.Buy, OrderSide.Sell)]
    [InlineData(OrderSide.Sell, OrderSide.Buy)]
    public void GivenRejectedOrderAtTheLimit_WhenOppositeOrderArrives_ThenItIsAccepted(
        OrderSide side, OrderSide opposite)
    {
        ReachLimit(side);
        Assert.Equal(OrderStatus.Rejected, Process(side, 1, 0.01m).Status);

        Assert.Equal(OrderStatus.Accepted, Process(opposite, 1, 0.01m).Status);
        Assert.Equal(99_999_999.99m, Math.Abs(_exposure.CurrentExposure));
    }

    [Fact]
    public void GivenNewExposure_WhenReadingUtilization_ThenItIsZero() =>
        Assert.Equal(0m, _exposure.UtilizationPercentage);

    [Theory]
    [InlineData(OrderSide.Buy)]
    [InlineData(OrderSide.Sell)]
    public void GivenSmallExposure_WhenReadingUtilization_ThenItIsPositiveAndNotRounded(OrderSide side)
    {
        Process(side, 1, 0.01m);

        Assert.Equal(0.00000001m, _exposure.UtilizationPercentage);
    }

    [Theory]
    [InlineData(OrderSide.Buy, OrderSide.Sell)]
    [InlineData(OrderSide.Sell, OrderSide.Buy)]
    public void GivenExactLimit_WhenReducedByOneCent_ThenUtilizationIsJustBelowOneHundred(
        OrderSide side, OrderSide opposite)
    {
        ReachLimit(side);
        Assert.Equal(100m, _exposure.UtilizationPercentage);

        Process(opposite, 1, 0.01m);
        Assert.Equal(99.99999999m, _exposure.UtilizationPercentage);
    }

    [Fact]
    public void GivenOrderForAnotherSymbol_WhenProcessing_ThenThrowsWithoutDeciding()
    {
        var order = TestOrders.Create(Symbol.VALE3);

        Assert.Throws<ArgumentException>(() => _exposure.Process(order, ProcessedAt));

        Assert.Null(order.Status);
        Assert.Equal(0m, _exposure.CurrentExposure);
    }

    [Fact]
    public void GivenProcessedOrder_WhenProcessingAgain_ThenThrowsAndItIsCountedOnce()
    {
        var order = Process(OrderSide.Buy, 100, 35.50m);

        Assert.Throws<InvalidOperationException>(() => _exposure.Process(order, ProcessedAt.AddMinutes(1)));

        Assert.Equal(3_550m, _exposure.CurrentExposure);
        Assert.Equal(ProcessedAt, order.ProcessedAt);
    }

    private Order Process(OrderSide side, int quantity, decimal price)
    {
        var order = TestOrders.Create(side: side, quantity: quantity, price: price);
        _exposure.Process(order, ProcessedAt);
        return order;
    }

    private void ReachLimit(OrderSide side)
    {
        // 4 x 50,000 x 500.00 = 100,000,000.00
        for (var i = 0; i < 4; i++)
            Assert.Equal(OrderStatus.Accepted, Process(side, 50_000, 500m).Status);
    }
}
