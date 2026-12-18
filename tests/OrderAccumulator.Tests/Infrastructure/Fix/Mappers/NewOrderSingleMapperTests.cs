using OrderAccumulator.Infrastructure.Fix.Mappers;
using QuickFix;
using QuickFix.Fields;
using DomainSymbol = OrderAccumulator.Domain.Orders.Symbol;
using OrderSide = OrderAccumulator.Domain.Orders.OrderSide;

namespace OrderAccumulator.Tests.Infrastructure.Fix.Mappers;

public class NewOrderSingleMapperTests
{
    private static readonly Guid ClOrdId = Guid.Parse(FixMessages.ClOrdId);

    [Fact]
    public void GivenGuidClOrdId_WhenMappingClOrdId_ThenReturnsTheSameGuid()
    {
        Assert.True(NewOrderSingleMapper.TryMapClOrdId(FixMessages.NewOrder(), out var clOrdId));

        Assert.Equal(ClOrdId, clOrdId);
    }

    [Theory]
    [InlineData("ORDER-7")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e")]
    public void GivenInvalidClOrdId_WhenMappingClOrdId_ThenReturnsFalse(string clOrdId) =>
        Assert.False(NewOrderSingleMapper.TryMapClOrdId(FixMessages.NewOrder(clOrdId), out _));

    [Theory]
    [InlineData("PETR4", '1', DomainSymbol.PETR4, OrderSide.Buy)]
    [InlineData("VALE3", '2', DomainSymbol.VALE3, OrderSide.Sell)]
    [InlineData("VIIA4", '1', DomainSymbol.VIIA4, OrderSide.Buy)]
    public void GivenLimitOrder_WhenMapping_ThenDomainOrderCarriesItsValues(
        string symbol, char side, DomainSymbol expectedSymbol, OrderSide expectedSide)
    {
        var (order, unsupported) = NewOrderSingleMapper.Map(
            FixMessages.NewOrder(FixMessages.ClOrdId, symbol, side, 99999m, 999.99m), ClOrdId);

        Assert.Null(unsupported);
        Assert.NotNull(order);
        Assert.Equal(ClOrdId, order.ClOrdId);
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
    [InlineData("PETR4", '1', '2', "0", "35.50", 13, "Quantity must be an integer between 1 and 99999.")]
    [InlineData("PETR4", '1', '2', "-1", "35.50", 13, "Quantity must be an integer between 1 and 99999.")]
    [InlineData("PETR4", '1', '2', "1.5", "35.50", 13, "Quantity must be an integer between 1 and 99999.")]
    [InlineData("PETR4", '1', '2', "100000", "35.50", 13, "Quantity must be an integer between 1 and 99999.")]
    [InlineData("PETR4", '1', '2', "2147483648", "35.50", 13, "Quantity must be an integer between 1 and 99999.")]
    [InlineData("PETR4", '1', '2', "100", "0", 99, "Price must be a multiple of 0.01 between 0.01 and 999.99.")]
    [InlineData("PETR4", '1', '2', "100", "1000", 99, "Price must be a multiple of 0.01 between 0.01 and 999.99.")]
    [InlineData("PETR4", '1', '2', "100", "35.505", 99, "Price must be a multiple of 0.01 between 0.01 and 999.99.")]
    [InlineData("PETR4", '1', '2', "100", "-0.01", 99, "Price must be a multiple of 0.01 between 0.01 and 999.99.")]
    public void GivenUnsupportedValue_WhenMapping_ThenReturnsRejectionReason(
        string symbol, char side, char ordType, string quantity, string price, int expectedReason, string expectedText)
    {
        var message = FixMessages.NewOrder(
            symbol: symbol, side: side, ordType: ordType, quantity: ParseDecimal(quantity), price: ParseDecimal(price));

        var (order, unsupported) = NewOrderSingleMapper.Map(message, ClOrdId);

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

        var exception = Assert.Throws<FieldNotFoundException>(() => NewOrderSingleMapper.Map(message, ClOrdId));

        Assert.Equal(tag, exception.Field);
    }

    [Fact]
    public void GivenTransactTimeWithoutKind_WhenMapping_ThenSubmittedAtIsTheSameInstantInUtc()
    {
        // QuickFIX/n returns an unspecified kind for a message read from the wire.
        var message = FixMessages.NewOrder();
        message.TransactTime = new TransactTime(new DateTime(2026, 12, 17, 14, 30, 15, 250, DateTimeKind.Unspecified));

        var (order, _) = NewOrderSingleMapper.Map(message, ClOrdId);

        Assert.Equal(new DateTimeOffset(2026, 12, 17, 14, 30, 15, 250, TimeSpan.Zero), order!.SubmittedAt);
        Assert.Equal(TimeSpan.Zero, order.SubmittedAt.Offset);
    }

    private static decimal ParseDecimal(string value) =>
        decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
