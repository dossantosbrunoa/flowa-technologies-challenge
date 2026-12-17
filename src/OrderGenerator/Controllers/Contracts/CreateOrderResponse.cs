using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Controllers.Contracts;

public sealed record CreateOrderResponse(Guid OrderId, OrderStatus Status, string Message);
