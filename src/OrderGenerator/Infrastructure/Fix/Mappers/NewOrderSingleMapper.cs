using OrderGenerator.Domain.Orders;
using QuickFix.Fields;
using QuickFix.FIX44;
using DomainSymbol = OrderGenerator.Domain.Orders.Symbol;

namespace OrderGenerator.Infrastructure.Fix.Mappers;

/// <summary>Maps an order to a FIX 4.4 limit NewOrderSingle. The order identifier becomes the ClOrdID.</summary>
public static class NewOrderSingleMapper
{
    public static NewOrderSingle Map(Order order) =>
        new(
            new ClOrdID(order.Id.ToString()),
            new QuickFix.Fields.Symbol(ToFix(order.Symbol)),
            new Side(ToFix(order.Side)),
            new TransactTime(DateTime.UtcNow),
            new OrdType(OrdType.LIMIT))
        {
            OrderQty = new OrderQty(order.Quantity),
            Price = new Price(order.Price),
        };

    private static string ToFix(DomainSymbol symbol) => symbol switch
    {
        DomainSymbol.PETR4 => "PETR4",
        DomainSymbol.VALE3 => "VALE3",
        DomainSymbol.VIIA4 => "VIIA4",
        _ => throw new ArgumentOutOfRangeException(nameof(symbol), symbol, "Unsupported symbol."),
    };

    // The numeric values of OrderSide do not match the FIX ones.
    private static char ToFix(OrderSide side) => side switch
    {
        OrderSide.Buy => Side.BUY,
        OrderSide.Sell => Side.SELL,
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Unsupported side."),
    };
}
