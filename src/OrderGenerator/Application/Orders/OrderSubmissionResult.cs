namespace OrderGenerator.Application.Orders;

public sealed record OrderSubmissionResult(Guid OrderId, SubmissionOutcome Outcome);
