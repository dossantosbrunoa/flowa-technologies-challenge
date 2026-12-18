using OrderGenerator.Application.Gateways;
using OrderGenerator.Application.Results;

using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Tests.Application.Gateways;

internal sealed class FakeOrderSubmissionGateway(
    Func<Order, OrderSubmissionOutcome> respond, OrderRejectionReason? rejectionReason = null) : IOrderSubmissionGateway
{
    private readonly List<Order> _received = [];

    public FakeOrderSubmissionGateway(OrderSubmissionOutcome outcome, OrderRejectionReason? rejectionReason = null)
        : this(_ => outcome, rejectionReason)
    {
    }

    public IReadOnlyList<Order> Received => _received;

    public Task<OrderSubmissionResult> SubmitAsync(Order order, CancellationToken cancellationToken)
    {
        _received.Add(order);
        return Task.FromResult(new OrderSubmissionResult(order.Id, respond(order), rejectionReason));
    }
}
