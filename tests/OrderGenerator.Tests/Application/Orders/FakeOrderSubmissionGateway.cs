using OrderGenerator.Application.Orders;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Tests.Application.Orders;

internal sealed class FakeOrderSubmissionGateway(Func<Order, SubmissionOutcome> respond) : IOrderSubmissionGateway
{
    private readonly List<Order> _received = [];

    public FakeOrderSubmissionGateway(SubmissionOutcome outcome)
        : this(_ => outcome)
    {
    }

    public IReadOnlyList<Order> Received => _received;

    public Task<SubmissionOutcome> SubmitAsync(Order order, CancellationToken cancellationToken)
    {
        _received.Add(order);
        return Task.FromResult(respond(order));
    }
}
