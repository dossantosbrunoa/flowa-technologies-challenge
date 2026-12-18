using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Application.Services;

/// <summary>Creates a new order with a server-generated identifier and submits it for processing.</summary>
public interface IOrderSubmissionService
{
    Task<OrderSubmissionResult> SubmitAsync(
        Symbol symbol,
        OrderSide side,
        int quantity,
        decimal price,
        CancellationToken cancellationToken);
}
