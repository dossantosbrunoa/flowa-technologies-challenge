using OrderGenerator.Domain.Orders;
using OrderGenerator.Infrastructure.Fix.Mappers;

namespace OrderGenerator.Tests.Infrastructure.Fix.Mappers;

public class NewOrderSingleMapperTests
{
    [Theory]
    [InlineData(Symbol.PETR4, OrderSide.Buy, "PETR4", '1')]
    [InlineData(Symbol.VALE3, OrderSide.Sell, "VALE3", '2')]
    [InlineData(Symbol.VIIA4, OrderSide.Buy, "VIIA4", '1')]
    public void GivenOrder_WhenMapping_ThenMessageIsAValidLimitOrderWithItsValues(
        Symbol symbol, OrderSide side, string expectedSymbol, char expectedSide)
    {
        var order = new Order(Guid.NewGuid(), symbol, side, 99999, 999.99m);

        var message = NewOrderSingleMapper.Map(order);

        Assert.Equal(order.Id.ToString(), message.ClOrdID.Value);
        Assert.Equal(expectedSymbol, message.Symbol.Value);
        Assert.Equal(expectedSide, message.Side.Value);
        Assert.Equal('2', message.OrdType.Value);
        Assert.Equal(99999m, message.OrderQty.Value);
        Assert.Equal(999.99m, message.Price.Value);
        Assert.Equal(DateTimeKind.Utc, message.TransactTime.Value.Kind);
        Assert.Equal(DateTime.UtcNow, message.TransactTime.Value, TimeSpan.FromMinutes(1));
        FixMessages.AssertValidFix44(message);
    }

    [Theory]
    [InlineData((Symbol)99, OrderSide.Buy)]
    [InlineData(Symbol.PETR4, (OrderSide)99)]
    public void GivenUndefinedEnumValue_WhenMapping_ThenThrows(Symbol symbol, OrderSide side)
    {
        var order = new Order(Guid.NewGuid(), symbol, side, 1, 1m);

        Assert.Throws<ArgumentOutOfRangeException>(() => NewOrderSingleMapper.Map(order));
    }
}
