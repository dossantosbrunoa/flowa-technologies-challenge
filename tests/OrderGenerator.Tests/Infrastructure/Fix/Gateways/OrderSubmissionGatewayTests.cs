using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;
using OrderGenerator.Infrastructure.Fix.Gateways;
using OrderGenerator.Infrastructure.Fix.Sessions;
using OrderGenerator.Infrastructure.Options;
using QuickFix.Fields;
using static OrderGenerator.Tests.Infrastructure.Fix.FixTestSupport;
using Symbol = OrderGenerator.Domain.Orders.Symbol;

namespace OrderGenerator.Tests.Infrastructure.Fix.Gateways;

public class OrderSubmissionGatewayTests : IDisposable
{
    private readonly TemporaryDirectory _stores = new();
    private readonly FixSessionOptions _options = new()
    {
        Host = "127.0.0.1",
        Port = GetFreePort(),
        SenderCompId = UniqueCompId("GEN"),
        TargetCompId = UniqueCompId("ACC"),
        HeartbeatIntervalSeconds = 1,
        ReconnectIntervalSeconds = 1,
        OrderResponseTimeoutSeconds = 20,
    };
    private readonly OrderSubmissionGateway _gateway;
    private readonly FixInitiatorHostedService _service;
    private readonly TestFixAcceptor _acceptor;

    public OrderSubmissionGatewayTests()
    {
        _options.FileStorePath = _stores.Combine("generator");
        var options = Options.Create(_options);
        _gateway = new OrderSubmissionGateway(options, NullLogger<OrderSubmissionGateway>.Instance);
        _service = new FixInitiatorHostedService(
            options,
            new FixInitiatorApplication(_gateway, NullLogger<FixInitiatorApplication>.Instance),
            NullLoggerFactory.Instance,
            NullLogger<FixInitiatorHostedService>.Instance);
        _acceptor = new TestFixAcceptor(
            _options.Port, _options.TargetCompId, _options.SenderCompId, _stores.Combine("accumulator"));
    }

    [Theory]
    [InlineData(ExecType.NEW, OrdStatus.NEW, OrderSubmissionOutcome.Accepted)]
    [InlineData(ExecType.REJECTED, OrdStatus.REJECTED, OrderSubmissionOutcome.Rejected)]
    public async Task GivenCounterpartyAnswers_WhenSubmitting_ThenReturnsItsOutcome(
        char execType, char ordStatus, OrderSubmissionOutcome expected)
    {
        _acceptor.OnOrder = received =>
            _acceptor.Send(FixMessages.Report(received.ClOrdID.Value, execType, ordStatus));
        await LogOnAsync();
        var order = NewOrder();

        var outcome = await SubmitAsync(order, CancellationToken.None);

        Assert.Equal(expected, outcome);
        Assert.Equal(order.Id.ToString(), Assert.Single(_acceptor.OrdersReceived).ClOrdID.Value);
    }

    [Fact]
    public async Task GivenCounterpartyRejectsForTheLimit_WhenSubmitting_ThenReturnsTheReason()
    {
        _acceptor.OnOrder = received => _acceptor.Send(FixMessages.Report(
            received.ClOrdID.Value, ExecType.REJECTED, OrdStatus.REJECTED, OrdRejReason.ORDER_EXCEEDS_LIMIT));
        await LogOnAsync();

        var result = await _gateway.SubmitAsync(NewOrder(), CancellationToken.None);

        Assert.Equal(OrderRejectionReason.ExposureLimitExceeded, result.RejectionReason);
    }

    [Fact]
    public async Task GivenSessionNotLoggedOn_WhenSubmitting_ThenReturnsUnavailable()
    {
        Assert.Equal(
            OrderSubmissionOutcome.Unavailable, await SubmitAsync(NewOrder(), CancellationToken.None));
    }

    [Fact]
    public async Task GivenNoAnswer_WhenTimeoutElapses_ThenReturnsUnknownWithoutRetryingAndIgnoresLateAnswer()
    {
        _options.OrderResponseTimeoutSeconds = 1;
        await LogOnAsync();
        var late = NewOrder();

        Assert.Equal(OrderSubmissionOutcome.Unknown, await SubmitAsync(late, CancellationToken.None));
        Assert.Single(_acceptor.OrdersReceived);

        // The late answer must neither break the session nor be taken as the next order's answer.
        _acceptor.OnOrder = received =>
        {
            _acceptor.Send(FixMessages.Report(late.Id.ToString()));
            _acceptor.Send(FixMessages.Report(received.ClOrdID.Value, ExecType.REJECTED, OrdStatus.REJECTED));
        };
        Assert.Equal(OrderSubmissionOutcome.Rejected, await SubmitAsync(NewOrder(), CancellationToken.None));
        Assert.True(IsLoggedOn(_options));
    }

    [Fact]
    public async Task GivenRefusalIdentifyingTheOrder_WhenSubmitting_ThenReturnsUnknownBeforeTheTimeout()
    {
        _acceptor.OnOrder = received => _acceptor.Send(FixMessages.Refusal(received.ClOrdID.Value));
        await LogOnAsync();

        var submission = SubmitAsync(NewOrder(), CancellationToken.None);

        Assert.Equal(OrderSubmissionOutcome.Unknown, await submission.WaitAsync(TimeSpan.FromSeconds(10)));
        await AssertNextOrderIsAcceptedAsync();
    }

    [Theory]
    [InlineData(MsgType.BUSINESS_MESSAGE_REJECT)]
    [InlineData(MsgType.REJECT)]
    public async Task GivenRefusalNotIdentifyingTheOrder_WhenTimeoutElapses_ThenReturnsUnknown(string msgType)
    {
        _options.OrderResponseTimeoutSeconds = 1;
        _acceptor.OnOrder = _ => _acceptor.Send(msgType == MsgType.REJECT
            ? new QuickFix.FIX44.Reject(new RefSeqNum(2))
            : FixMessages.Refusal(orderId: null));
        await LogOnAsync();

        Assert.Equal(
            OrderSubmissionOutcome.Unknown, await SubmitAsync(NewOrder(), CancellationToken.None));
        await AssertNextOrderIsAcceptedAsync();
    }

    [Fact]
    public async Task GivenOrderWaiting_WhenSessionDrops_ThenReturnsUnknownBeforeTheTimeout()
    {
        await LogOnAsync();
        var submission = SubmitAsync(NewOrder(), CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => !_acceptor.OrdersReceived.IsEmpty));

        _acceptor.Stop();

        Assert.Equal(OrderSubmissionOutcome.Unknown, await submission.WaitAsync(TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public async Task GivenOrderWaiting_WhenCallerCancels_ThenReturnsUnknown()
    {
        await LogOnAsync();
        using var cancellation = new CancellationTokenSource();
        var submission = SubmitAsync(NewOrder(), cancellation.Token);
        Assert.True(await WaitUntilAsync(() => !_acceptor.OrdersReceived.IsEmpty));

        cancellation.Cancel();

        Assert.Equal(OrderSubmissionOutcome.Unknown, await submission);
    }

    [Fact]
    public async Task GivenConcurrentOrders_WhenAnsweredInReverseOrder_ThenEachGetsItsOwnOutcome()
    {
        await LogOnAsync();
        var orders = Enumerable.Range(0, 10).Select(_ => NewOrder()).ToArray();
        var submissions = orders.Select(order => SubmitAsync(order, CancellationToken.None)).ToArray();
        Assert.True(await WaitUntilAsync(() => _acceptor.OrdersReceived.Count == orders.Length));

        for (var i = orders.Length - 1; i >= 0; i--)
        {
            _acceptor.Send(i % 2 == 0
                ? FixMessages.Report(orders[i].Id.ToString())
                : FixMessages.Report(orders[i].Id.ToString(), ExecType.REJECTED, OrdStatus.REJECTED));
        }

        var outcomes = await Task.WhenAll(submissions);
        Assert.Equal(
            orders.Select((_, i) => i % 2 == 0 ? OrderSubmissionOutcome.Accepted : OrderSubmissionOutcome.Rejected), outcomes);
    }

    private async Task<OrderSubmissionOutcome> SubmitAsync(Order order, CancellationToken cancellationToken)
    {
        var result = await _gateway.SubmitAsync(order, cancellationToken);
        Assert.Equal(order.Id, result.OrderId);
        return result.Outcome;
    }

    private static Order NewOrder() => new(Guid.NewGuid(), Symbol.PETR4, OrderSide.Buy, 100, 35.50m);

    /// <summary>Checks that the session still works and that the refusal was not answered.</summary>
    private async Task AssertNextOrderIsAcceptedAsync()
    {
        _options.OrderResponseTimeoutSeconds = 20;
        _acceptor.OnOrder = received => _acceptor.Send(FixMessages.Report(received.ClOrdID.Value));

        Assert.Equal(
            OrderSubmissionOutcome.Accepted, await SubmitAsync(NewOrder(), CancellationToken.None));
        Assert.Equal(0, _acceptor.OtherMessagesReceived);
    }

    private async Task LogOnAsync()
    {
        _acceptor.Start();
        await _service.StartAsync(CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && _acceptor.IsLoggedOn), "Session did not log on.");
    }

    public void Dispose()
    {
        _service.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        _service.Dispose();
        _acceptor.Stop();
        _acceptor.Dispose();
        _stores.Dispose();
    }
}
