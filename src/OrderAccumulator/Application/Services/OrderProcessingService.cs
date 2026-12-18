using Microsoft.Extensions.Options;
using OrderAccumulator.Application.Options;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Services;

/// <summary>
/// Temporary (INC-004): gives every order the same configured answer so the FIX exchange can be
/// exercised. It evaluates no exposure and no limit; to be replaced by the financial exposure rule.
/// </summary>
public sealed class OrderProcessingService(
    IOptions<ProvisionalOrderResponseOptions> options,
    ILogger<OrderProcessingService> logger) : IOrderProcessingService
{
    public const string RejectionReason = "Provisional rejection: exposure is not evaluated yet.";

    public OrderProcessingResult Process(Order order)
    {
        var result = options.Value.Outcome == ProvisionalOutcome.Accepted
            ? OrderProcessingResult.Accepted
            : OrderProcessingResult.Rejected(RejectionReason);
        logger.LogInformation(
            "Order {OrderId}: provisional decision {Decision} (exposure limit not evaluated)",
            order.Id, result.IsAccepted ? ProvisionalOutcome.Accepted : ProvisionalOutcome.Rejected);
        return result;
    }
}
