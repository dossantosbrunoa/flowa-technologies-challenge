using System.Globalization;
using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Tests.Domain.Orders;

public class OrderTests
{
    private static readonly Guid ClOrdId = Guid.NewGuid();

    [Theory]
    [InlineData(1, "0.01")]
    [InlineData(100, "35.5")]
    [InlineData(100, "35.500")]
    [InlineData(99_999, "999.99")]
    public void GivenValuesWithinLimits_WhenCreating_ThenOrderCarriesThemWithoutDecision(int quantity, string price)
    {
        var created = Order.TryCreate(
            ClOrdId, Symbol.VALE3, OrderSide.Sell, quantity, Parse(price), TestOrders.SubmittedAt, out var order, out var reason);

        Assert.True(created);
        Assert.Null(reason);
        Assert.NotNull(order);
        Assert.Equal(ClOrdId, order.ClOrdId);
        Assert.NotEqual(Guid.Empty, order.Id);
        Assert.NotEqual(ClOrdId, order.Id);
        Assert.Equal(Symbol.VALE3, order.Symbol);
        Assert.Equal(OrderSide.Sell, order.Side);
        Assert.Equal(quantity, order.Quantity);
        Assert.Equal(Parse(price), order.Price);
        Assert.Equal(TestOrders.SubmittedAt, order.SubmittedAt);
        Assert.Null(order.Status);
        Assert.Null(order.RejectionReason);
        Assert.Null(order.ProcessedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100_000)]
    public void GivenQuantityOutsideLimits_WhenCreating_ThenReasonIsQuantity(int quantity) =>
        AssertInvalid(InvalidOrderReason.Quantity, quantity: quantity);

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    [InlineData("0.009")]
    [InlineData("35.505")]
    [InlineData("999.991")]
    [InlineData("1000")]
    public void GivenPriceOutsideLimitsOrIncrement_WhenCreating_ThenReasonIsPrice(string price) =>
        AssertInvalid(InvalidOrderReason.Price, price: Parse(price));

    [Fact]
    public void GivenEmptyClOrdId_WhenCreating_ThenReasonIsClOrdId() =>
        AssertInvalid(InvalidOrderReason.ClOrdId, clOrdId: Guid.Empty);

    [Fact]
    public void GivenUndefinedSymbol_WhenCreating_ThenReasonIsSymbol() =>
        AssertInvalid(InvalidOrderReason.Symbol, symbol: (Symbol)99);

    [Fact]
    public void GivenUndefinedSide_WhenCreating_ThenReasonIsSide() =>
        AssertInvalid(InvalidOrderReason.Side, side: (OrderSide)99);

    [Fact]
    public void GivenSameValuesWrittenDifferently_WhenComparingTerms_ThenTheyAreTheSame() =>
        Assert.True(TestOrders.Create(price: 35.5m).HasSameTerms(TestOrders.Create(price: 35.50m)));

    [Theory]
    [InlineData(Symbol.VALE3, OrderSide.Buy, 100, "35.50")]
    [InlineData(Symbol.PETR4, OrderSide.Sell, 100, "35.50")]
    [InlineData(Symbol.PETR4, OrderSide.Buy, 101, "35.50")]
    [InlineData(Symbol.PETR4, OrderSide.Buy, 100, "35.51")]
    public void GivenAnyDifferentValue_WhenComparingTerms_ThenTheyDiffer(
        Symbol symbol, OrderSide side, int quantity, string price) =>
        Assert.False(TestOrders.Create(Symbol.PETR4, OrderSide.Buy, 100, 35.50m)
            .HasSameTerms(TestOrders.Create(symbol, side, quantity, Parse(price))));

    [Fact]
    public void GivenUnprocessedOrder_WhenReadingItsValues_ThenTotalIsPriceTimesQuantityAndImpactIsZero()
    {
        var order = TestOrders.Create(quantity: Order.MaxQuantity, price: Order.MaxPrice);

        Assert.Equal(99_998_000.01m, order.TotalValue);
        Assert.Equal(0m, order.ExposureImpact);
    }

    [Theory]
    [InlineData(OrderSide.Buy, 3_550)]
    [InlineData(OrderSide.Sell, -3_550)]
    public void GivenAcceptedOrder_WhenReadingItsImpact_ThenItIsTheTotalWithTheSignOfItsSide(
        OrderSide side, decimal expected)
    {
        var order = TestOrders.Create(side: side, quantity: 100, price: 35.50m);

        new FinancialExposure(order.Symbol, TestOrders.SubmittedAt).Process(order, TestOrders.SubmittedAt);

        Assert.Equal(OrderStatus.Accepted, order.Status);
        Assert.Equal(3_550m, order.TotalValue);
        Assert.Equal(expected, order.ExposureImpact);
    }

    [Fact]
    public void GivenRejectedOrder_WhenReadingItsImpact_ThenItIsZeroButTheTotalRemains()
    {
        var exposure = new FinancialExposure(Symbol.PETR4, TestOrders.SubmittedAt);
        exposure.Process(TestOrders.Create(quantity: Order.MaxQuantity, price: Order.MaxPrice), TestOrders.SubmittedAt);
        var order = TestOrders.Create(quantity: Order.MaxQuantity, price: Order.MaxPrice);

        exposure.Process(order, TestOrders.SubmittedAt);

        Assert.Equal(OrderStatus.Rejected, order.Status);
        Assert.Equal(99_998_000.01m, order.TotalValue);
        Assert.Equal(0m, order.ExposureImpact);
    }

    private static void AssertInvalid(
        InvalidOrderReason expected,
        Guid? clOrdId = null,
        Symbol symbol = Symbol.PETR4,
        OrderSide side = OrderSide.Buy,
        int quantity = 100,
        decimal price = 35.50m)
    {
        var created = Order.TryCreate(
            clOrdId ?? ClOrdId, symbol, side, quantity, price, TestOrders.SubmittedAt, out var order, out var reason);

        Assert.False(created);
        Assert.Null(order);
        Assert.Equal(expected, reason);
    }

    private static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
