using OrderGenerator.Application.Gateways;
using OrderGenerator.Application.Results;
using OrderGenerator.Application.Services.Interfaces;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Application.Services;

/// <inheritdoc cref="IOrderSubmissionService"/>
public sealed class OrderSubmissionService(IOrderSubmissionGateway gateway, ILogger<OrderSubmissionService> logger)
    : IOrderSubmissionService
{
    public async Task<OrderSubmissionResult> SubmitAsync(
        Guid idempotencyKey,
        Symbol symbol,
        OrderSide side,
        int quantity,
        decimal price,
        CancellationToken cancellationToken)
    {
        var order = new Order(idempotencyKey, symbol, side, quantity, price);
        logger.LogInformation(
            "Order {OrderId}: received ({Side} {Quantity} {Symbol} at {Price})",
            order.Id, side, quantity, symbol, price);

        var result = await gateway.SubmitAsync(order, cancellationToken);

        logger.LogInformation("Order {OrderId}: submission finished as {Outcome}", order.Id, result.Outcome);
        return result;
    }
}
