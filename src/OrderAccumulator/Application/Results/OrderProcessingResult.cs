using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Results;

/// <summary>
/// Answer to an order. Only a rejection has a reason, and only a conflict has no <see cref="OrderId"/>, as
/// the identifier found belongs to another order.
/// </summary>
public sealed record OrderProcessingResult
{
    private OrderProcessingResult(
        OrderProcessingOutcome outcome, Guid? orderId = null, RejectionReason? rejectionReason = null)
    {
        Outcome = outcome;
        OrderId = orderId;
        RejectionReason = rejectionReason;
    }

    public static OrderProcessingResult IdentityConflict { get; } = new(OrderProcessingOutcome.IdentityConflict);

    public OrderProcessingOutcome Outcome { get; }

    public Guid? OrderId { get; }

    public RejectionReason? RejectionReason { get; }

    public static OrderProcessingResult Accepted(Guid orderId) => new(OrderProcessingOutcome.Accepted, orderId);

    public static OrderProcessingResult Rejected(Guid orderId, RejectionReason reason) =>
        new(OrderProcessingOutcome.Rejected, orderId, reason);
}
