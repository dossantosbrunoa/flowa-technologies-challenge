using System.Globalization;
using QuickFix.Fields;
using QuickFix.FIX44;
using InvalidOrderReason = OrderAccumulator.Domain.Orders.InvalidOrderReason;
using DomainSymbol = OrderAccumulator.Domain.Orders.Symbol;
using Order = OrderAccumulator.Domain.Orders.Order;
using OrderSide = OrderAccumulator.Domain.Orders.OrderSide;

namespace OrderAccumulator.Infrastructure.Fix.Mappers;

/// <summary>Why a well-formed NewOrderSingle is not supported (OrdRejReason value and text).</summary>
public sealed record UnsupportedOrder(int OrdRejReason, string Text);

/// <summary>Maps a FIX 4.4 NewOrderSingle to the domain order.</summary>
public static class NewOrderSingleMapper
{
    private static readonly string InvalidQuantity = string.Create(
        CultureInfo.InvariantCulture,
        $"Quantity must be an integer between {Order.MinQuantity} and {Order.MaxQuantity}.");

    private static readonly string InvalidPrice = string.Create(
        CultureInfo.InvariantCulture,
        $"Price must be a multiple of {Order.PriceIncrement} between {Order.MinPrice} and {Order.MaxPrice}.");

    /// <summary>
    /// Reads the ClOrdID, the GUID assigned by the OrderGenerator. Returns false when the
    /// value is not one, in the format the OrderGenerator correlates answers by.
    /// </summary>
    public static bool TryMapClOrdId(NewOrderSingle message, out Guid clOrdId) =>
        Guid.TryParseExact(message.ClOrdID.Value, "D", out clOrdId) && clOrdId != Guid.Empty;

    /// <summary>
    /// Returns either the order or the reason it is not supported. A missing field throws
    /// FieldNotFoundException, which QuickFIX/n answers with a BusinessMessageReject: the FIX 4.4
    /// dictionary does not require OrderQty nor Price.
    /// </summary>
    public static (Order? Order, UnsupportedOrder? Unsupported) Map(NewOrderSingle message, Guid clOrdId)
    {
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
        // Only what an int cannot represent; the accepted range is a domain rule.
        if (quantity is < int.MinValue or > int.MaxValue || decimal.Truncate(quantity) != quantity)
            return Unsupported(OrdRejReason.INCORRECT_QUANTITY, InvalidQuantity);

        var price = message.Price.Value;
        // FIX timestamps are UTC, but QuickFIX/n returns them without a DateTimeKind.
        var submittedAt = new DateTimeOffset(DateTime.SpecifyKind(message.TransactTime.Value, DateTimeKind.Utc));

        if (Order.TryCreate(
            clOrdId, symbol, side, (int)quantity, price, submittedAt, out var order, out var invalidReason))
            return (order, null);

        return invalidReason switch
        {
            InvalidOrderReason.Quantity => Unsupported(OrdRejReason.INCORRECT_QUANTITY, InvalidQuantity),
            InvalidOrderReason.Price => Unsupported(OrdRejReason.OTHER, InvalidPrice),
            // The ClOrdID, symbol and side were already checked.
            _ => throw new InvalidOperationException($"Unexpected invalid order: {invalidReason}."),
        };
    }

    private static (Order?, UnsupportedOrder?) Unsupported(int reason, string text) =>
        (null, new UnsupportedOrder(reason, text));
}
