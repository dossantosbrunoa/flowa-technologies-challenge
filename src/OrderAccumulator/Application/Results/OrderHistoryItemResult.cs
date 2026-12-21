using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Results;

/// <summary>
/// A processed order. <see cref="OrderId"/> is the ClOrdID given by the sender; <see cref="ExposureImpact"/> is how
/// much the order changed the exposure (zero when rejected).
/// </summary>
public sealed record OrderHistoryItemResult(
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
