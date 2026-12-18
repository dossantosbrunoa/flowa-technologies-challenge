using System.Text.Json.Serialization;
using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Controllers.Contracts;

/// <summary>
/// Answer to an order. Clients must rely on <see cref="Status"/> and <see cref="RejectionReason"/>, which is
/// present only in a rejection; <see cref="Message"/> is a description for people.
/// </summary>
public sealed record CreateOrderResponse(
    Guid OrderId,
    OrderStatus Status,
    string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    OrderRejectionReason? RejectionReason = null);
