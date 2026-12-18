using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Application.Gateways;

/// <summary>Boundary that delivers orders to the order processor.</summary>
public interface IOrderSubmissionGateway
{
    Task<OrderSubmissionOutcome> SubmitAsync(Order order, CancellationToken cancellationToken);
}
