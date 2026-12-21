using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Application.Services.Interfaces;

/// <summary>
/// Creates an order and submits it for processing. The idempotency key, chosen by the client, becomes the
/// order identifier, so repeating it with the same terms never counts the order twice.
/// </summary>
public interface IOrderSubmissionService
{
    Task<OrderSubmissionResult> SubmitAsync(
        Guid idempotencyKey,
        Symbol symbol,
        OrderSide side,
        int quantity,
        decimal price,
        CancellationToken cancellationToken);
}
