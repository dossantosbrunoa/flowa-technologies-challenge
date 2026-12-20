using System.Diagnostics.CodeAnalysis;
using OrderGenerator.Application.Results;
using QuickFix.FIX44;
using QuickFix.Fields;

namespace OrderGenerator.Infrastructure.Fix.Mappers;

/// <summary>Interprets a FIX 4.4 ExecutionReport answering a submitted order.</summary>
public static class ExecutionReportMapper
{
    /// <summary>
    /// Returns false when the report does not identify an order or does not state, in both ExecType
    /// and OrdStatus, that it was accepted (New) or rejected. Such a report proves neither result.
    /// </summary>
    public static bool TryMap(ExecutionReport report, [NotNullWhen(true)] out OrderSubmissionResult? result)
    {
        result = null;

        if (!report.IsSetClOrdID() || !Guid.TryParseExact(report.ClOrdID.Value, "D", out var orderId)
            || !report.IsSetExecType() || !report.IsSetOrdStatus())
        {
            return false;
        }

        switch (report.ExecType.Value, report.OrdStatus.Value)
        {
            case (ExecType.NEW, OrdStatus.NEW):
                result = new OrderSubmissionResult(orderId, OrderSubmissionOutcome.Accepted);
                return true;
            case (ExecType.REJECTED, OrdStatus.REJECTED):
                result = new OrderSubmissionResult(orderId, OrderSubmissionOutcome.Rejected, MapReason(report));
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Whether the report repeats the terms of the order sent. A ClOrdID may be reused with other terms, and
    /// a late report about the first order must not answer the second one.
    /// </summary>
    public static bool HasTermsOf(ExecutionReport report, NewOrderSingle order) =>
        report.IsSetSymbol() && report.Symbol.Value == order.Symbol.Value
        && report.IsSetSide() && report.Side.Value == order.Side.Value
        && report.IsSetOrderQty() && report.OrderQty.Value == order.OrderQty.Value
        && report.IsSetPrice() && report.Price.Value == order.Price.Value;

    // The Text field is not used: the API must not expose the content of FIX messages.
    private static OrderRejectionReason MapReason(ExecutionReport report) =>
        report.IsSetOrdRejReason() && report.OrdRejReason.Value == OrdRejReason.ORDER_EXCEEDS_LIMIT
            ? OrderRejectionReason.ExposureLimitExceeded
            : OrderRejectionReason.Other;
}
