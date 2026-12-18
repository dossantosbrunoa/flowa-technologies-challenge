using OrderAccumulator.Infrastructure.Fix.Sessions;
using QuickFix;
using QuickFix.DataDictionary;
using QuickFix.FIX44;
using QuickFix.Fields;
using Message = QuickFix.Message;

namespace OrderAccumulator.Tests.Infrastructure.Fix;

internal static class FixMessages
{
    private static readonly DataDictionary Dictionary = new(FixSessionSettingsFactory.DataDictionaryPath);

    public const string ClOrdId = "0f8fad5b-d9cb-469f-a165-70867728950e";

    public static NewOrderSingle NewOrder(
        string clOrdId = ClOrdId,
        string symbol = "PETR4",
        char side = Side.BUY,
        decimal quantity = 100m,
        decimal price = 35.50m,
        char ordType = OrdType.LIMIT) =>
        new(new ClOrdID(clOrdId), new Symbol(symbol), new Side(side), new TransactTime(DateTime.UtcNow),
            new OrdType(ordType))
        {
            OrderQty = new OrderQty(quantity),
            Price = new Price(price),
        };

    /// <summary>Serializes the message, as sent on the wire, and validates it against the FIX 4.4 dictionary.</summary>
    public static void AssertValidFix44(Message message)
    {
        message.Header.SetField(new BeginString("FIX.4.4"));
        message.Header.SetField(new SenderCompID("SENDER"));
        message.Header.SetField(new TargetCompID("TARGET"));
        message.Header.SetField(new MsgSeqNum(1));
        message.Header.SetField(new SendingTime(DateTime.UtcNow));

        var parsed = new Message();
        parsed.FromString(message.ConstructString(), true, Dictionary, Dictionary, new DefaultMessageFactory());
        DataDictionary.Validate(
            parsed, Dictionary, Dictionary, "FIX.4.4", message.Header.GetString(Tags.MsgType));
    }
}
