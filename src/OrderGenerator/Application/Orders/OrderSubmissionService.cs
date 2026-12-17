using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Application.Orders;

/// <summary>Creates a new order with a server-generated identifier and submits it through the gateway.</summary>
public sealed class OrderSubmissionService(IOrderSubmissionGateway gateway)
{
    public async Task<OrderSubmissionResult> SubmitAsync(
        Symbol symbol,
        OrderSide side,
        int quantity,
        decimal price,
        CancellationToken cancellationToken)
    {
        var order = new Order(Guid.NewGuid(), symbol, side, quantity, price);
        var outcome = await gateway.SubmitAsync(order, cancellationToken);
        return new OrderSubmissionResult(order.Id, outcome);
    }
}
