using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Application.Orders;

/// <summary>Boundary that delivers orders to the order processor (simulated for now).</summary>
public interface IOrderSubmissionGateway
{
    Task<SubmissionOutcome> SubmitAsync(Order order, CancellationToken cancellationToken);
}
