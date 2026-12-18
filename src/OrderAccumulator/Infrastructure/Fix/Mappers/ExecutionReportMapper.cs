using QuickFix.Fields;
using QuickFix.FIX44;

namespace OrderAccumulator.Infrastructure.Fix.Mappers;

/// <summary>
/// Maps the answer to a NewOrderSingle to a FIX 4.4 ExecutionReport. Accepting an order reports it as
/// New, with nothing executed (CumQty and AvgPx are zero). OrderID and ExecID are new GUIDs, unique
/// across restarts without persistence.
/// </summary>
public static class ExecutionReportMapper
{
    public static ExecutionReport MapAccepted(NewOrderSingle order) =>
        Create(order, ExecType.NEW, OrdStatus.NEW, leavesQty: order.OrderQty.Value);

    public static ExecutionReport MapRejected(NewOrderSingle order, int ordRejReason, string text)
    {
        var report = Create(order, ExecType.REJECTED, OrdStatus.REJECTED, leavesQty: 0m);
        report.OrdRejReason = new OrdRejReason(ordRejReason);
        report.Text = new Text(text);
        return report;
    }

    private static ExecutionReport Create(NewOrderSingle order, char execType, char ordStatus, decimal leavesQty)
    {
        var report = new ExecutionReport(
            new OrderID(Guid.NewGuid().ToString()),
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
