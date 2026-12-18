using OrderGenerator.Application.Gateways;
using OrderGenerator.Application.Results;

using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Tests.Application.Gateways;

internal sealed class FakeOrderSubmissionGateway(Func<Order, OrderSubmissionOutcome> respond) : IOrderSubmissionGateway
{
    private readonly List<Order> _received = [];

    public FakeOrderSubmissionGateway(OrderSubmissionOutcome outcome)
        : this(_ => outcome)
    {
    }

    public IReadOnlyList<Order> Received => _received;

    public Task<OrderSubmissionOutcome> SubmitAsync(Order order, CancellationToken cancellationToken)
    {
        _received.Add(order);
        return Task.FromResult(respond(order));
    }
}
