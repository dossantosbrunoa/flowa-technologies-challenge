namespace OrderGenerator.Application.Results;

/// <summary>Why the order processor rejected an order.</summary>
public enum OrderRejectionReason
{
    /// <summary>The order would exceed the financial exposure limit of its symbol.</summary>
    ExposureLimitExceeded,

    /// <summary>Any other reason, which the OrderGenerator does not distinguish.</summary>
    Other,
}
