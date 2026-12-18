namespace OrderGenerator.Application.Results;

/// <summary>Result of submitting an order. Only a rejection has a reason.</summary>
public sealed record OrderSubmissionResult(
    Guid OrderId, OrderSubmissionOutcome Outcome, OrderRejectionReason? RejectionReason = null);
