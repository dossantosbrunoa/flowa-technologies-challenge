using QuickFix.Fields;
using QuickFix.FIX44;
using DomainSymbol = OrderAccumulator.Domain.Orders.Symbol;
using Order = OrderAccumulator.Domain.Orders.Order;
using OrderSide = OrderAccumulator.Domain.Orders.OrderSide;

namespace OrderAccumulator.Infrastructure.Fix.Mappers;

/// <summary>Why a well-formed NewOrderSingle is not supported (OrdRejReason value and text).</summary>
public sealed record UnsupportedOrder(int OrdRejReason, string Text);

/// <summary>Maps a FIX 4.4 NewOrderSingle to the domain order.</summary>
public static class NewOrderSingleMapper
{
    /// <summary>
    /// Returns either the order or the reason it is not supported. A missing field throws
    /// FieldNotFoundException, which QuickFIX/n answers with a BusinessMessageReject: the FIX 4.4
    /// dictionary does not require OrderQty nor Price.
    /// </summary>
    public static (Order? Order, UnsupportedOrder? Unsupported) Map(NewOrderSingle message)
    {
        var id = message.ClOrdID.Value;

        DomainSymbol symbol;
        switch (message.Symbol.Value)
        {
            case "PETR4": symbol = DomainSymbol.PETR4; break;
            case "VALE3": symbol = DomainSymbol.VALE3; break;
            case "VIIA4": symbol = DomainSymbol.VIIA4; break;
            default: return Unsupported(OrdRejReason.UNKNOWN_SYMBOL, "Unknown symbol.");
        }

        OrderSide side;
        switch (message.Side.Value)
        {
            case Side.BUY: side = OrderSide.Buy; break;
            case Side.SELL: side = OrderSide.Sell; break;
            default: return Unsupported(OrdRejReason.UNSUPPORTED_ORDER_CHARACTERISTIC, "Unsupported side.");
        }

        if (message.OrdType.Value != OrdType.LIMIT)
            return Unsupported(OrdRejReason.UNSUPPORTED_ORDER_CHARACTERISTIC, "Only limit orders are supported.");

        var quantity = message.OrderQty.Value;
        if (quantity <= 0 || quantity > int.MaxValue || decimal.Truncate(quantity) != quantity)
            return Unsupported(OrdRejReason.INCORRECT_QUANTITY, "Quantity must be a positive integer.");

        var price = message.Price.Value;
        if (price <= 0)
            return Unsupported(OrdRejReason.OTHER, "Price must be positive.");

        return (new Order(id, symbol, side, (int)quantity, price), null);
    }

    private static (Order?, UnsupportedOrder?) Unsupported(int reason, string text) =>
        (null, new UnsupportedOrder(reason, text));
}
