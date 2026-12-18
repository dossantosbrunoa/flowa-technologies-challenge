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
    public static bool TryMap(ExecutionReport report, out Guid orderId, out OrderSubmissionOutcome outcome)
    {
        orderId = Guid.Empty;
        outcome = OrderSubmissionOutcome.Unknown;

        if (!report.IsSetClOrdID() || !Guid.TryParseExact(report.ClOrdID.Value, "D", out orderId)
            || !report.IsSetExecType() || !report.IsSetOrdStatus())
        {
            return false;
        }

        switch (report.ExecType.Value, report.OrdStatus.Value)
        {
            case (ExecType.NEW, OrdStatus.NEW):
                outcome = OrderSubmissionOutcome.Accepted;
                return true;
            case (ExecType.REJECTED, OrdStatus.REJECTED):
                outcome = OrderSubmissionOutcome.Rejected;
                return true;
            default:
                return false;
        }
    }
}
