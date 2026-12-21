using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Controllers.Contracts;

/// <summary>
/// A processed order. <see cref="OrderId"/> is the identifier its sender gave it (the Idempotency-Key of the
/// OrderGenerator). <see cref="ExposureImpact"/> is the total value with the sign of its effect on the exposure, zero
/// when rejected. <see cref="RejectionReason"/> is null unless rejected. Times are in UTC.
/// </summary>
public sealed record OrderResponse(
    Guid OrderId,
    Symbol Symbol,
    OrderSide Side,
    int Quantity,
    decimal Price,
    decimal TotalValue,
    decimal ExposureImpact,
    OrderStatus Status,
    RejectionReason? RejectionReason,
    DateTimeOffset SubmittedAt,
    DateTimeOffset ProcessedAt);
