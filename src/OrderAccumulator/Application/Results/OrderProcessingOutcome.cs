namespace OrderAccumulator.Application.Results;

public enum OrderProcessingOutcome
{
    /// <summary>The order counts towards the exposure. It is not an execution.</summary>
    Accepted,

    /// <summary>The order does not count towards the exposure.</summary>
    Rejected,

    /// <summary>The ClOrdID belongs to an order with other terms. This one was not evaluated.</summary>
    IdentityConflict,
}
