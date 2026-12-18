using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Options;
using OrderGenerator.Application.Gateways;
using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;
using OrderGenerator.Infrastructure.Fix.Mappers;
using OrderGenerator.Infrastructure.Fix.Sessions;
using OrderGenerator.Infrastructure.Options;
using QuickFix;
using QuickFix.FIX44;
using QuickFix.Fields;

namespace OrderGenerator.Infrastructure.Fix.Gateways;

/// <summary>
/// Sends orders to the OrderAccumulator over the FIX session and waits for the ExecutionReport with
/// the same ClOrdID. An order is sent once and never retried: without an answer its result is unknown.
/// </summary>
public sealed class OrderSubmissionGateway(
    IOptions<FixSessionOptions> options,
    ILogger<OrderSubmissionGateway> logger) : IOrderSubmissionGateway
{
    private readonly ConcurrentDictionary<Guid, PendingOrder> _pending = new();

    public async Task<OrderSubmissionResult> SubmitAsync(Order order, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var sessionId = FixSessionSettingsFactory.CreateSessionId(settings);
        var message = NewOrderSingleMapper.Map(order);
        var pending = new PendingOrder();

        // Registered before sending, as the answer may arrive before SendToTarget returns.
        _pending[order.Id] = pending;
        try
        {
            // QuickFIX/n would also send between connecting and logging on, and the order would be lost.
            var session = Session.LookupSession(sessionId);
            if (session == null || !session.IsLoggedOn)
            {
                logger.LogWarning("Order {OrderId}: not sent, the FIX session is not logged on", order.Id);
                return new OrderSubmissionResult(order.Id, OrderSubmissionOutcome.Unavailable);
            }

            logger.LogInformation("Order {OrderId}: sending NewOrderSingle", order.Id);
            if (!Session.SendToTarget(message, sessionId))
            {
                // The connection failed while sending: nothing proves the order was not delivered.
                logger.LogWarning("Order {OrderId}: sending failed, result unknown", order.Id);
                return Unknown(order.Id);
            }

            return await pending.Answer.Task.WaitAsync(
                TimeSpan.FromSeconds(settings.OrderResponseTimeoutSeconds), cancellationToken);
        }
        catch (TimeoutException)
        {
            logger.LogWarning(
                "Order {OrderId}: no ExecutionReport within {TimeoutSeconds} s, result unknown",
                order.Id, settings.OrderResponseTimeoutSeconds);
            return Unknown(order.Id);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Order {OrderId}: the caller stopped waiting, result unknown", order.Id);
            return Unknown(order.Id);
        }
        finally
        {
            _pending.TryRemove(order.Id, out _);
        }
    }

    /// <summary>Delivers a received ExecutionReport to the order waiting for it.</summary>
    internal void HandleExecutionReport(ExecutionReport report)
    {
        if (!ExecutionReportMapper.TryMap(report, out var result))
        {
            logger.LogWarning(
                "Order {OrderId}: ExecutionReport ignored, it states neither acceptance nor rejection " +
                "(ExecType {ExecType}, OrdStatus {OrdStatus})",
                Read(report, Tags.ClOrdID), Read(report, Tags.ExecType), Read(report, Tags.OrdStatus));
            return;
        }

        if (!_pending.TryGetValue(result.OrderId, out var pending))
        {
            logger.LogWarning(
                "Order {OrderId}: ExecutionReport {Outcome} ignored, no order is waiting for it (late or unknown)",
                result.OrderId, result.Outcome);
            return;
        }

        logger.LogInformation(
            "Order {OrderId}: ExecutionReport {Outcome} received after {ElapsedMilliseconds} ms " +
            "(OrderID {FixOrderId}, ExecID {ExecId}, text {Text})",
            result.OrderId, result.Outcome, (long)Stopwatch.GetElapsedTime(pending.StartedAt).TotalMilliseconds,
            Read(report, Tags.OrderID), Read(report, Tags.ExecID), Read(report, Tags.Text));
        pending.Answer.TrySetResult(result);
    }

    /// <summary>
    /// Releases the order identified by a technical refusal, as no ExecutionReport will follow. The
    /// refusal is not a business rejection, so the result is unknown. Without an identified order,
    /// the submission ends by timeout.
    /// </summary>
    internal void HandleBusinessMessageReject(BusinessMessageReject reject)
    {
        if (reject.IsSetBusinessRejectRefID()
            && Guid.TryParseExact(reject.BusinessRejectRefID.Value, "D", out var orderId)
            && _pending.TryGetValue(orderId, out var pending)
            && pending.Answer.TrySetResult(Unknown(orderId)))
        {
            logger.LogWarning("Order {OrderId}: refused for a technical reason, result unknown", orderId);
        }
    }

    /// <summary>
    /// Releases the orders waiting for an answer: it may still be resent after the next logon, but
    /// nobody knows when. It is then ignored, as no order is waiting for it.
    /// </summary>
    internal void HandleSessionLost()
    {
        foreach (var (orderId, pending) in _pending)
        {
            if (pending.Answer.TrySetResult(Unknown(orderId)))
                logger.LogWarning("Order {OrderId}: FIX session lost before the answer, result unknown", orderId);
        }
    }

    private static OrderSubmissionResult Unknown(Guid orderId) => new(orderId, OrderSubmissionOutcome.Unknown);

    private static string Read(ExecutionReport report, int tag) =>
        report.IsSetField(tag) ? report.GetString(tag) : "(none)";

    private sealed class PendingOrder
    {
        public long StartedAt { get; } = Stopwatch.GetTimestamp();

        // Continuations must not run on the QuickFIX/n session thread.
        public TaskCompletionSource<OrderSubmissionResult> Answer { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
