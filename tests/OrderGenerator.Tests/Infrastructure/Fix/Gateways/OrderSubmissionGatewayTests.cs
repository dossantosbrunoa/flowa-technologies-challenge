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
    private const string ConflictText = "ClOrdID already used by an order with other terms.";
    private const string FailureText = "The order could not be processed.";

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

    [Fact]
    public async Task GivenOrderWaiting_WhenSubmittingItAgain_ThenOnlyTheFirstIsSentAndGetsTheAnswer()
    {
        await LogOnAsync();
        var order = NewOrder();
        var first = SubmitAsync(order, CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => !_acceptor.OrdersReceived.IsEmpty));

        Assert.Equal(OrderSubmissionOutcome.InProgress, await SubmitAsync(order, CancellationToken.None));
        // The refused submission must not have released the first one.
        Assert.Equal(OrderSubmissionOutcome.InProgress, await SubmitAsync(order, CancellationToken.None));
        _acceptor.Send(FixMessages.Report(order.Id.ToString()));

        Assert.Equal(OrderSubmissionOutcome.Accepted, await first);
        Assert.Single(_acceptor.OrdersReceived);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GivenUnknownResult_WhenSubmittingTheOrderAgain_ThenItIsSentAsANewMessageAndAnswered(bool byTimeout)
    {
        await LogOnAsync();
        var order = NewOrder();
        await SubmitWithoutAnswerAsync(order, byTimeout);
        _acceptor.OnOrder = received => _acceptor.Send(FixMessages.Report(received.ClOrdID.Value));

        Assert.Equal(OrderSubmissionOutcome.Accepted, await SubmitAsync(order, CancellationToken.None));

        var received = _acceptor.OrdersReceived.ToArray();
        Assert.Equal(2, received.Length);
        Assert.Equal(received[0].ClOrdID.Value, received[1].ClOrdID.Value);
        Assert.True(SeqNumOf(received[1]) > SeqNumOf(received[0]));
        Assert.False(received[1].Header.IsSetField(Tags.PossDupFlag));
    }

    [Fact]
    public async Task GivenSessionUnavailable_WhenItReturns_ThenTheSameOrderCanBeSent()
    {
        var order = NewOrder();
        Assert.Equal(OrderSubmissionOutcome.Unavailable, await SubmitAsync(order, CancellationToken.None));
        _acceptor.OnOrder = received => _acceptor.Send(FixMessages.Report(received.ClOrdID.Value));
        await LogOnAsync();

        Assert.Equal(OrderSubmissionOutcome.Accepted, await SubmitAsync(order, CancellationToken.None));
    }

    [Fact]
    public async Task GivenSessionLostWhileWaiting_WhenSubmittingTheOrderAgain_ThenItIsNoLongerInProgress()
    {
        await LogOnAsync();
        var order = NewOrder();
        var submission = SubmitAsync(order, CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => !_acceptor.OrdersReceived.IsEmpty));
        _acceptor.Stop();
        Assert.Equal(OrderSubmissionOutcome.Unknown, await submission.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.True(await WaitUntilAsync(() => !IsLoggedOn(_options)));

        Assert.Equal(OrderSubmissionOutcome.Unavailable, await SubmitAsync(order, CancellationToken.None));
    }

    [Fact]
    public async Task GivenReportWithOtherTerms_WhenWaiting_ThenItIsIgnoredAndTheRightOneAnswers()
    {
        _acceptor.OnOrder = received =>
        {
            var late = FixMessages.Report(received.ClOrdID.Value);
            late.OrderQty = new OrderQty(200m);
            _acceptor.Send(late);
            _acceptor.Send(FixMessages.Report(received.ClOrdID.Value, ExecType.REJECTED, OrdStatus.REJECTED));
        };
        await LogOnAsync();

        Assert.Equal(OrderSubmissionOutcome.Rejected, await SubmitAsync(NewOrder(), CancellationToken.None));
    }

    [Theory]
    [InlineData(true, ConflictText, OrderSubmissionOutcome.IdentityConflict)]
    [InlineData(true, FailureText, OrderSubmissionOutcome.Unknown)]
    [InlineData(true, null, OrderSubmissionOutcome.Unknown)]
    [InlineData(false, ConflictText, OrderSubmissionOutcome.Unknown)]
    public async Task GivenRefusalOfThisSubmission_WhenWaiting_ThenOnlyAProvenConflictIsReported(
        bool withRefSeqNum, string? text, OrderSubmissionOutcome expected)
    {
        _acceptor.OnOrder = received => _acceptor.Send(FixMessages.Refusal(
            received.ClOrdID.Value, withRefSeqNum ? SeqNumOf(received) : null, text));
        await LogOnAsync();

        var submission = SubmitAsync(NewOrder(), CancellationToken.None);

        Assert.Equal(expected, await submission.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Theory]
    [InlineData(ConflictText)]
    [InlineData(FailureText)]
    public async Task GivenRefusalOfAnEarlierSubmission_WhenWaitingAgain_ThenItIsIgnored(string text)
    {
        await LogOnAsync();
        var order = NewOrder();
        await SubmitWithoutAnswerAsync(order);
        var earlier = SeqNumOf(Assert.Single(_acceptor.OrdersReceived));
        _acceptor.OnOrder = received =>
        {
            _acceptor.Send(FixMessages.Refusal(received.ClOrdID.Value, earlier, text));
            _acceptor.Send(FixMessages.Report(received.ClOrdID.Value));
        };

        Assert.Equal(OrderSubmissionOutcome.Accepted, await SubmitAsync(order, CancellationToken.None));
    }

    [Fact]
    public async Task GivenEarlierSubmissionResentByTheProtocol_WhenRefused_ThenTheCurrentOneKeepsItsSequenceNumber()
    {
        await LogOnAsync();
        var order = NewOrder();
        await SubmitWithoutAnswerAsync(order);
        var earlier = SeqNumOf(Assert.Single(_acceptor.OrdersReceived));
        _acceptor.OnOrder = received =>
        {
            // The generator handles these in order, so the order is resent before the refusals arrive.
            _acceptor.Send(new QuickFix.FIX44.ResendRequest(new BeginSeqNo(earlier), new EndSeqNo(earlier)));
            _acceptor.Send(FixMessages.Refusal(received.ClOrdID.Value, earlier, FailureText));
            _acceptor.Send(FixMessages.Refusal(received.ClOrdID.Value, SeqNumOf(received), ConflictText));
        };

        Assert.Equal(OrderSubmissionOutcome.IdentityConflict, await SubmitAsync(order, CancellationToken.None));
    }

    /// <summary>Submits an order that the counterparty receives and does not answer.</summary>
    private async Task SubmitWithoutAnswerAsync(Order order, bool byTimeout = false)
    {
        using var cancellation = new CancellationTokenSource();
        if (byTimeout)
            _options.OrderResponseTimeoutSeconds = 1;
        var submission = SubmitAsync(order, cancellation.Token);
        Assert.True(await WaitUntilAsync(() => !_acceptor.OrdersReceived.IsEmpty));
        if (!byTimeout)
            cancellation.Cancel();

        Assert.Equal(OrderSubmissionOutcome.Unknown, await submission);
        _options.OrderResponseTimeoutSeconds = 20;
    }

    private static ulong SeqNumOf(QuickFix.FIX44.NewOrderSingle order) => order.Header.GetULong(Tags.MsgSeqNum);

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
