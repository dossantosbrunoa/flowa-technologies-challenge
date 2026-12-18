using OrderAccumulator.Application.Services;
using OrderAccumulator.Infrastructure.Fix.Mappers;
using QuickFix;
using QuickFix.Fields;
using QuickFix.FIX44;
using Message = QuickFix.Message;

namespace OrderAccumulator.Infrastructure.Fix.Handlers;

/// <summary>Processes each NewOrderSingle received and answers it with an ExecutionReport.</summary>
public sealed class NewOrderSingleHandler(
    IOrderProcessingService orderProcessingService,
    ILogger<NewOrderSingleHandler> logger)
{
    /// <summary>
    /// Only a missing field throws (FieldNotFoundException), which QuickFIX/n answers with a
    /// BusinessMessageReject.
    /// </summary>
    public void Handle(NewOrderSingle order, SessionID sessionId)
    {
        var orderId = order.ClOrdID.Value;
        Message reply;
        try
        {
            reply = Answer(order, orderId);
        }
        catch (Exception exception) when (exception is not FieldNotFoundException)
        {
            // QuickFIX/n only logs unexpected exceptions and does not advance the expected sequence
            // number, which would stall the session. This is a failure, not a business rejection.
            logger.LogError(exception, "Order {OrderId}: processing failed", orderId);
            reply = CreateProcessingFailure(order, orderId);
        }

        Send(reply, sessionId, orderId);
    }

    private ExecutionReport Answer(NewOrderSingle message, string orderId)
    {
        var (order, unsupported) = NewOrderSingleMapper.Map(message);
        ExecutionReport report;
        if (order is null)
        {
            logger.LogWarning(
                "Order {OrderId}: NewOrderSingle received but not supported: {Reason}", orderId, unsupported!.Text);
            report = ExecutionReportMapper.MapRejected(message, unsupported.OrdRejReason, unsupported.Text);
        }
        else
        {
            logger.LogInformation(
                "Order {OrderId}: NewOrderSingle received ({Side} {Quantity} {Symbol} at {Price})",
                orderId, order.Side, order.Quantity, order.Symbol, order.Price);
            var result = orderProcessingService.Process(order);
            report = result.IsAccepted
                ? ExecutionReportMapper.MapAccepted(message)
                : ExecutionReportMapper.MapRejected(message, OrdRejReason.OTHER, result.RejectionReason!);
        }

        logger.LogInformation(
            "Order {OrderId}: sending ExecutionReport {ExecType} (OrderID {FixOrderId}, ExecID {ExecId})",
            orderId, report.ExecType.Value == ExecType.NEW ? "New" : "Rejected",
            report.OrderID.Value, report.ExecID.Value);
        return report;
    }

    private static BusinessMessageReject CreateProcessingFailure(NewOrderSingle order, string orderId) =>
        new(new RefMsgType(MsgType.NEWORDERSINGLE), new BusinessRejectReason(BusinessRejectReason.OTHER))
        {
            RefSeqNum = new RefSeqNum(order.Header.GetULong(Tags.MsgSeqNum)),
            BusinessRejectRefID = new BusinessRejectRefID(orderId),
            Text = new Text("The order could not be processed."),
        };

    private void Send(Message reply, SessionID sessionId, string orderId)
    {
        try
        {
            if (!Session.SendToTarget(reply, sessionId))
                logger.LogWarning("Order {OrderId}: the answer could not be sent", orderId);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Order {OrderId}: sending the answer failed", orderId);
        }
    }
}
