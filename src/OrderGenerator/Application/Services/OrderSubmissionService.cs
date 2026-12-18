using OrderGenerator.Application.Gateways;
using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Application.Services;

/// <inheritdoc cref="IOrderSubmissionService"/>
public sealed class OrderSubmissionService(IOrderSubmissionGateway gateway, ILogger<OrderSubmissionService> logger)
    : IOrderSubmissionService
{
    public async Task<OrderSubmissionResult> SubmitAsync(
        Symbol symbol,
        OrderSide side,
        int quantity,
        decimal price,
        CancellationToken cancellationToken)
    {
        var order = new Order(Guid.NewGuid(), symbol, side, quantity, price);
        logger.LogInformation(
            "Order {OrderId}: received ({Side} {Quantity} {Symbol} at {Price})",
            order.Id, side, quantity, symbol, price);

        var outcome = await gateway.SubmitAsync(order, cancellationToken);

        logger.LogInformation("Order {OrderId}: submission finished as {Outcome}", order.Id, outcome);
        return new OrderSubmissionResult(order.Id, outcome);
    }
}
