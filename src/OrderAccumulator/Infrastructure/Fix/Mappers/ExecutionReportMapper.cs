using OrderAccumulator.Domain.Orders;
using QuickFix.Fields;
using QuickFix.FIX44;
using Symbol = QuickFix.Fields.Symbol;

namespace OrderAccumulator.Infrastructure.Fix.Mappers;

/// <summary>
/// Maps the answer to a NewOrderSingle to a FIX 4.4 ExecutionReport. Accepting an order reports it as
/// New, with nothing executed (CumQty and AvgPx are zero). OrderID is the identifier the
/// OrderAccumulator gave to the order; ExecID identifies the report, so it is new in each one.
/// </summary>
public static class ExecutionReportMapper
{
    public static ExecutionReport MapAccepted(NewOrderSingle order, Guid orderId) =>
        Create(order, orderId, ExecType.NEW, OrdStatus.NEW, leavesQty: order.OrderQty.Value);

    public static ExecutionReport MapRejected(NewOrderSingle order, Guid orderId, RejectionReason reason) =>
        reason switch
        {
            RejectionReason.ExposureLimitExceeded => MapRejected(
                order, orderId, OrdRejReason.ORDER_EXCEEDS_LIMIT, "Financial exposure limit exceeded."),
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unsupported rejection reason."),
        };

    /// <summary>The order was not saved, so its OrderID is given only to this report.</summary>
    public static ExecutionReport MapUnsupported(NewOrderSingle order, UnsupportedOrder unsupported) =>
        MapRejected(order, Guid.NewGuid(), unsupported.OrdRejReason, unsupported.Text);

    private static ExecutionReport MapRejected(NewOrderSingle order, Guid orderId, int ordRejReason, string text)
    {
        var report = Create(order, orderId, ExecType.REJECTED, OrdStatus.REJECTED, leavesQty: 0m);
        report.OrdRejReason = new OrdRejReason(ordRejReason);
        report.Text = new Text(text);
        return report;
    }

    private static ExecutionReport Create(
        NewOrderSingle order, Guid orderId, char execType, char ordStatus, decimal leavesQty)
    {
        var report = new ExecutionReport(
            new OrderID(orderId.ToString()),
            new ExecID(Guid.NewGuid().ToString()),
            new ExecType(execType),
            new OrdStatus(ordStatus),
            new Symbol(order.Symbol.Value),
            new Side(order.Side.Value),
            new LeavesQty(leavesQty),
            new CumQty(0m),
            new AvgPx(0m))
        {
            ClOrdID = new ClOrdID(order.ClOrdID.Value),
            TransactTime = new TransactTime(DateTime.UtcNow),
        };

        // Not required by the dictionary, so a rejected order may not carry them.
        if (order.IsSetOrderQty())
            report.OrderQty = new OrderQty(order.OrderQty.Value);
        if (order.IsSetPrice())
            report.Price = new Price(order.Price.Value);

        return report;
    }
}
