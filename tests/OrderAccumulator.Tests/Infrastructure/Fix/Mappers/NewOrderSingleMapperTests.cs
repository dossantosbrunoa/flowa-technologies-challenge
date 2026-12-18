using OrderAccumulator.Infrastructure.Fix.Mappers;
using QuickFix;
using QuickFix.Fields;
using DomainSymbol = OrderAccumulator.Domain.Orders.Symbol;
using OrderSide = OrderAccumulator.Domain.Orders.OrderSide;

namespace OrderAccumulator.Tests.Infrastructure.Fix.Mappers;

public class NewOrderSingleMapperTests
{
    [Theory]
    [InlineData("PETR4", '1', DomainSymbol.PETR4, OrderSide.Buy)]
    [InlineData("VALE3", '2', DomainSymbol.VALE3, OrderSide.Sell)]
    [InlineData("VIIA4", '1', DomainSymbol.VIIA4, OrderSide.Buy)]
    public void GivenLimitOrder_WhenMapping_ThenDomainOrderCarriesItsValues(
        string symbol, char side, DomainSymbol expectedSymbol, OrderSide expectedSide)
    {
        var (order, unsupported) = NewOrderSingleMapper.Map(
            FixMessages.NewOrder("ORDER-7", symbol, side, 99999m, 999.99m));

        Assert.Null(unsupported);
        Assert.NotNull(order);
        Assert.Equal("ORDER-7", order.Id);
        Assert.Equal(expectedSymbol, order.Symbol);
        Assert.Equal(expectedSide, order.Side);
        Assert.Equal(99999, order.Quantity);
        Assert.Equal(999.99m, order.Price);
    }

    [Theory]
    [InlineData("ITUB4", '1', '2', "100", "35.50", 1, "Unknown symbol.")]
    [InlineData("petr4", '1', '2', "100", "35.50", 1, "Unknown symbol.")]
    [InlineData("PETR4", '5', '2', "100", "35.50", 11, "Unsupported side.")]
    [InlineData("PETR4", '1', '1', "100", "35.50", 11, "Only limit orders are supported.")]
    [InlineData("PETR4", '1', '2', "0", "35.50", 13, "Quantity must be a positive integer.")]
    [InlineData("PETR4", '1', '2', "-1", "35.50", 13, "Quantity must be a positive integer.")]
    [InlineData("PETR4", '1', '2', "1.5", "35.50", 13, "Quantity must be a positive integer.")]
    [InlineData("PETR4", '1', '2', "2147483648", "35.50", 13, "Quantity must be a positive integer.")]
    [InlineData("PETR4", '1', '2', "100", "0", 99, "Price must be positive.")]
    [InlineData("PETR4", '1', '2', "100", "-0.01", 99, "Price must be positive.")]
    public void GivenUnsupportedValue_WhenMapping_ThenReturnsRejectionReason(
        string symbol, char side, char ordType, string quantity, string price, int expectedReason, string expectedText)
    {
        var message = FixMessages.NewOrder(
            symbol: symbol, side: side, ordType: ordType, quantity: ParseDecimal(quantity), price: ParseDecimal(price));

        var (order, unsupported) = NewOrderSingleMapper.Map(message);

        Assert.Null(order);
        Assert.Equal(new UnsupportedOrder(expectedReason, expectedText), unsupported);
    }

    [Theory]
    [InlineData(Tags.OrderQty)]
    [InlineData(Tags.Price)]
    public void GivenMissingField_WhenMapping_ThenThrowsFieldNotFoundForThatField(int tag)
    {
        var message = FixMessages.NewOrder();
        message.RemoveField(tag);

        var exception = Assert.Throws<FieldNotFoundException>(() => NewOrderSingleMapper.Map(message));

        Assert.Equal(tag, exception.Field);
    }

    private static decimal ParseDecimal(string value) =>
        decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
