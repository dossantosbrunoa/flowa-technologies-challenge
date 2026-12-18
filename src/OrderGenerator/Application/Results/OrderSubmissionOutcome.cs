namespace OrderGenerator.Application.Results;

/// <summary>Result of an order submission attempt.</summary>
public enum OrderSubmissionOutcome
{
    /// <summary>The order was accepted.</summary>
    Accepted,

    /// <summary>The order was rejected.</summary>
    Rejected,

    /// <summary>The order could not be sent; it is known not to have been submitted.</summary>
    Unavailable,

    /// <summary>The order may have been submitted but no answer was received (for example, a timeout).</summary>
    Unknown,
}
