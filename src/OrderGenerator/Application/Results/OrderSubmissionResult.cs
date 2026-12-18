namespace OrderGenerator.Application.Results;

public sealed record OrderSubmissionResult(Guid OrderId, OrderSubmissionOutcome Outcome);
