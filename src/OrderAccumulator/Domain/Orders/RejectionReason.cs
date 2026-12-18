namespace OrderAccumulator.Domain.Orders;

/// <summary>Stable business code telling why a valid order was rejected.</summary>
public enum RejectionReason
{
    ExposureLimitExceeded,
}
