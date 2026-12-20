using OrderGenerator.Infrastructure.Fix.Sessions;
using QuickFix;
using QuickFix.DataDictionary;
using QuickFix.FIX44;
using QuickFix.Fields;
using Message = QuickFix.Message;

namespace OrderGenerator.Tests.Infrastructure.Fix;

internal static class FixMessages
{
    private static readonly DataDictionary Dictionary = new(FixSessionSettingsFactory.DataDictionaryPath);

    /// <summary>An ExecutionReport for a buy of 100 PETR4 at 35.50; by default, an acceptance.</summary>
    public static ExecutionReport Report(
        string clOrdId, char execType = ExecType.NEW, char ordStatus = OrdStatus.NEW, int? ordRejReason = null)
    {
        var report = new ExecutionReport(new OrderID("O-1"), new ExecID("E-1"), new ExecType(execType), new OrdStatus(ordStatus),
            new Symbol("PETR4"), new Side(Side.BUY), new LeavesQty(100m), new CumQty(0m), new AvgPx(0m))
        {
            ClOrdID = new ClOrdID(clOrdId),
            OrderQty = new OrderQty(100m),
            Price = new Price(35.50m),
        };
        if (ordRejReason != null)
            report.OrdRejReason = new OrdRejReason(ordRejReason.Value);
        return report;
    }

    /// <summary>A technical refusal of an order, as sent by the OrderAccumulator or by QuickFIX/n.</summary>
    public static BusinessMessageReject Refusal(string? orderId, ulong? refSeqNum = null, string? text = null)
    {
        var reject = new BusinessMessageReject(
            new RefMsgType(MsgType.NEWORDERSINGLE), new BusinessRejectReason(BusinessRejectReason.OTHER));
        if (orderId is not null)
            reject.BusinessRejectRefID = new BusinessRejectRefID(orderId);
        if (refSeqNum is not null)
            reject.RefSeqNum = new RefSeqNum(refSeqNum.Value);
        if (text is not null)
            reject.Text = new Text(text);
        return reject;
    }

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
