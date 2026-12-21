using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Infrastructure.Fix.Mappers;
using QuickFix;
using QuickFix.FIX44;
using QuickFix.Fields;
using Message = QuickFix.Message;
using Order = OrderAccumulator.Domain.Orders.Order;

namespace OrderAccumulator.Infrastructure.Fix.Handlers;

/// <summary>Processes each NewOrderSingle received and answers it with an ExecutionReport.</summary>
public sealed class NewOrderSingleHandler(
    IServiceScopeFactory scopeFactory,
    ILogger<NewOrderSingleHandler> logger)
{
    /// <summary>
    /// Only a missing field throws (FieldNotFoundException), which QuickFIX/n answers with a
    /// BusinessMessageReject.
    /// </summary>
    public void Handle(NewOrderSingle order, SessionID sessionId)
    {
        // Logs identify the order by its ClOrdID, the only identifier both applications know from the start.
        var orderId = order.ClOrdID.Value;
        Message reply;
        try
        {
            if (NewOrderSingleMapper.TryMapClOrdId(order, out var clOrdId))
            {
                reply = Answer(order, clOrdId);
            }
            else
            {
                logger.LogWarning("Order {OrderId}: refused, the ClOrdID is not a valid GUID", orderId);
                reply = CreateRefusal(order, orderId, "ClOrdID must be a non-empty GUID.");
            }
        }
        catch (Exception exception) when (exception is not FieldNotFoundException)
        {
            // QuickFIX/n only logs unexpected exceptions and does not advance the expected sequence
            // number, which would stall the session. This is a failure, not a business rejection.
            logger.LogError(exception, "Order {OrderId}: processing failed", orderId);
            reply = CreateRefusal(order, orderId, "The order could not be processed.");
        }

        Send(reply, sessionId, orderId);
    }

    private Message Answer(NewOrderSingle message, Guid clOrdId)
    {
        var (order, unsupported) = NewOrderSingleMapper.Map(message, clOrdId);
        ExecutionReport report;
        if (order is null)
        {
            logger.LogWarning(
                "Order {OrderId}: NewOrderSingle received but not supported: {Reason}", clOrdId, unsupported!.Text);
            report = ExecutionReportMapper.MapUnsupported(message, unsupported);
        }
        else
        {
            logger.LogInformation(
                "Order {OrderId}: NewOrderSingle received ({Side} {Quantity} {Symbol} at {Price})",
                clOrdId, order.Side, order.Quantity, order.Symbol, order.Price);
            var result = Process(order);
            switch (result.Outcome)
            {
                case OrderProcessingOutcome.Accepted:
                    report = ExecutionReportMapper.MapAccepted(message, result.OrderId!.Value);
                    break;
                case OrderProcessingOutcome.Rejected:
                    report = ExecutionReportMapper.MapRejected(
                        message, result.OrderId!.Value, result.RejectionReason!.Value);
                    break;
                case OrderProcessingOutcome.IdentityConflict:
                    // Not an ExecutionReport: it would state a decision on the order that owns the ClOrdID.
                    return CreateRefusal(
                        message, clOrdId.ToString(), "ClOrdID already used by an order with other terms.");
                default:
                    throw new InvalidOperationException($"Unsupported processing outcome: {result.Outcome}.");
            }
        }

        logger.LogInformation(
            "Order {OrderId}: sending ExecutionReport {ExecType} (OrderID {FixOrderId}, ExecID {ExecId})",
            clOrdId, report.ExecType.Value == ExecType.NEW ? "New" : "Rejected",
            report.OrderID.Value, report.ExecID.Value);
        return report;
    }

    /// <summary>
    /// Each order has its own scope, hence its own database context. It ends before the answer is sent,
    /// so no transaction is open while communicating.
    /// </summary>
    private OrderProcessingResult Process(Order order)
    {
        using var scope = scopeFactory.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IOrderProcessingService>().Process(order);
    }

    /// <summary>A technical refusal: it states no business decision on the order.</summary>
    private static BusinessMessageReject CreateRefusal(NewOrderSingle order, string orderId, string text) =>
        new(new RefMsgType(MsgType.NEWORDERSINGLE), new BusinessRejectReason(BusinessRejectReason.OTHER))
        {
            RefSeqNum = new RefSeqNum(order.Header.GetULong(Tags.MsgSeqNum)),
            BusinessRejectRefID = new BusinessRejectRefID(orderId),
            Text = new Text(text),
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
