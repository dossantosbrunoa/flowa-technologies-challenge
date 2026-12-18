namespace OrderAccumulator.Application.Results;

/// <summary>Answer to an order: accepted, or rejected with a reason. Acceptance is not an execution.</summary>
public sealed record OrderProcessingResult
{
    private OrderProcessingResult(string? rejectionReason) => RejectionReason = rejectionReason;

    public static OrderProcessingResult Accepted { get; } = new(rejectionReason: null);

    public string? RejectionReason { get; }

    public bool IsAccepted => RejectionReason is null;

    public static OrderProcessingResult Rejected(string reason) => new(reason);
}
