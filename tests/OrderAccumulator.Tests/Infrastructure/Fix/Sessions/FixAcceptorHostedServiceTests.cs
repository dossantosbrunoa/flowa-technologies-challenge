using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Fix.Handlers;
using OrderAccumulator.Infrastructure.Fix.Sessions;
using OrderAccumulator.Infrastructure.Options;
using OrderAccumulator.Tests.Application.Services;
using QuickFix.FIX44;
using QuickFix.Fields;
using Symbol = QuickFix.Fields.Symbol;
using static OrderAccumulator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderAccumulator.Tests.Infrastructure.Fix.Sessions;

public class FixAcceptorHostedServiceTests : IDisposable
{
    private readonly int _port = GetFreePort();
    private readonly string _accumulatorCompId = UniqueCompId("ACC");
    private readonly string _generatorCompId = UniqueCompId("GEN");
    private readonly FixSessionOptions _options;
    private readonly FixAcceptorHostedService _service;
    private readonly TestFixInitiator _initiator;
    private Func<Order, OrderProcessingResult> _process = _ => OrderProcessingResult.Accepted;

    public FixAcceptorHostedServiceTests()
    {
        _options = new FixSessionOptions
        {
            AcceptHost = "127.0.0.1",
            Port = _port,
            SenderCompId = _accumulatorCompId,
            TargetCompId = _generatorCompId,
        };
        _service = new FixAcceptorHostedService(
            Options.Create(_options),
            new FixAcceptorApplication(
                new NewOrderSingleHandler(
                    new StubOrderProcessingService(order => _process(order)),
                    NullLogger<NewOrderSingleHandler>.Instance),
                NullLogger<FixAcceptorApplication>.Instance),
            NullLoggerFactory.Instance,
            NullLogger<FixAcceptorHostedService>.Instance);
        _initiator = new TestFixInitiator(_port, _generatorCompId, _accumulatorCompId);
    }

    [Fact]
    public async Task GivenRunningAcceptor_WhenInitiatorConnects_ThenSessionLogsOn()
    {
        await _service.StartAsync(CancellationToken.None);
        _initiator.Start();

        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && _initiator.IsLoggedOn));
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenSeveralHeartbeatIntervalsElapse_ThenHeartbeatsKeepSessionAlive()
    {
        await _service.StartAsync(CancellationToken.None);
        _initiator.Start();
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options)));

        // The acceptor follows the heartbeat interval proposed in the initiator's Logon (1 s here).
        Assert.True(await WaitUntilAsync(() => _initiator.HeartbeatsReceived >= 2));
        Assert.True(IsLoggedOn(_options));
        Assert.True(_initiator.IsLoggedOn);
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenUnsupportedMessageArrives_ThenItIsRefusedWithBusinessMessageReject()
    {
        await LogOnAsync();

        var reply = await ExchangeAsync(new OrderCancelRequest(
            new OrigClOrdID("ORDER-1"),
            new ClOrdID("CANCEL-1"),
            new Symbol("PETR4"),
            new Side(Side.BUY),
            new TransactTime(DateTime.UtcNow))
        {
            OrderQty = new OrderQty(100),
        });

        Assert.Equal(MsgType.BUSINESS_MESSAGE_REJECT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal(MsgType.ORDER_CANCEL_REQUEST, reply.GetString(Tags.RefMsgType));
        Assert.Equal(BusinessRejectReason.UNSUPPORTED_MESSAGE_TYPE, reply.GetInt(Tags.BusinessRejectReason));
        Assert.True(IsLoggedOn(_options));
    }

    [Fact]
    public async Task GivenProcessorAccepts_WhenOrderArrives_ThenExecutionReportIsNew()
    {
        Order? processed = null;
        _process = order =>
        {
            processed = order;
            return OrderProcessingResult.Accepted;
        };
        await LogOnAsync();

        var reply = await ExchangeAsync(FixMessages.NewOrder("ORDER-7"));

        Assert.Equal(MsgType.EXECUTION_REPORT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal("ORDER-7", reply.GetString(Tags.ClOrdID));
        Assert.Equal("0", reply.GetString(Tags.ExecType));
        Assert.Equal("0", reply.GetString(Tags.OrdStatus));
        Assert.Equal("ORDER-7", processed?.Id);
    }

    [Fact]
    public async Task GivenProcessorRejects_WhenOrderArrives_ThenExecutionReportIsRejectedWithReason()
    {
        _process = _ => OrderProcessingResult.Rejected("Not today.");
        await LogOnAsync();

        var reply = await ExchangeAsync(FixMessages.NewOrder("ORDER-7"));

        Assert.Equal(MsgType.EXECUTION_REPORT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal("ORDER-7", reply.GetString(Tags.ClOrdID));
        Assert.Equal("8", reply.GetString(Tags.ExecType));
        Assert.Equal("8", reply.GetString(Tags.OrdStatus));
        Assert.Equal(OrdRejReason.OTHER, reply.GetInt(Tags.OrdRejReason));
        Assert.Equal("Not today.", reply.GetString(Tags.Text));
    }

    [Fact]
    public async Task GivenUnknownSymbol_WhenOrderArrives_ThenItIsRejectedWithoutReachingTheProcessor()
    {
        var processed = false;
        _process = _ =>
        {
            processed = true;
            return OrderProcessingResult.Accepted;
        };
        await LogOnAsync();

        var reply = await ExchangeAsync(FixMessages.NewOrder(symbol: "ITUB4"));

        Assert.Equal("8", reply.GetString(Tags.ExecType));
        Assert.Equal(OrdRejReason.UNKNOWN_SYMBOL, reply.GetInt(Tags.OrdRejReason));
        Assert.False(processed);
    }

    [Fact]
    public async Task GivenOrderWithoutPrice_WhenItArrives_ThenItIsRefusedWithBusinessMessageReject()
    {
        await LogOnAsync();
        var order = FixMessages.NewOrder();
        order.RemoveField(Tags.Price);

        var reply = await ExchangeAsync(order);

        Assert.Equal(MsgType.BUSINESS_MESSAGE_REJECT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal(MsgType.NEWORDERSINGLE, reply.GetString(Tags.RefMsgType));
        Assert.Equal(
            BusinessRejectReason.CONDITIONALLY_REQUIRED_FIELD_MISSING, reply.GetInt(Tags.BusinessRejectReason));
    }

    [Fact]
    public async Task GivenProcessingFails_WhenNextOrderArrives_ThenFailureIsReportedAndSessionKeepsWorking()
    {
        _process = order => order.Id == "FAILS"
            ? throw new InvalidOperationException("internal detail")
            : OrderProcessingResult.Accepted;
        await LogOnAsync();

        var failure = await ExchangeAsync(FixMessages.NewOrder("FAILS"));

        Assert.Equal(MsgType.BUSINESS_MESSAGE_REJECT, failure.Header.GetString(Tags.MsgType));
        Assert.Equal("FAILS", failure.GetString(Tags.BusinessRejectRefID));
        Assert.Equal("The order could not be processed.", failure.GetString(Tags.Text));
        FixMessages.AssertValidFix44(failure);

        Assert.True(_initiator.Send(FixMessages.NewOrder("WORKS")));
        Assert.True(await WaitUntilAsync(() => _initiator.ApplicationMessagesReceived.Count == 2));
        var reply = _initiator.ApplicationMessagesReceived.Last();
        Assert.Equal("WORKS", reply.GetString(Tags.ClOrdID));
        Assert.Equal("0", reply.GetString(Tags.ExecType));
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenStopped_ThenLogoutIsSentAndPortIsReleased()
    {
        await _service.StartAsync(CancellationToken.None);
        _initiator.Start();
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && _initiator.IsLoggedOn), "Session did not log on.");

        await _service.StopAsync(CancellationToken.None);

        // QuickFIX/n logs the session out before closing the listening socket, so the initiator
        // (reconnecting every second) may log on again in between and receive a second Logout.
        var done = await WaitUntilAsync(() => _initiator.LogoutsReceived >= 1 && !_initiator.IsLoggedOn);
        Assert.True(done, $"logouts={_initiator.LogoutsReceived} loggedOn={_initiator.IsLoggedOn}");
        Assert.False(IsLoggedOn(_options));
        var listener = new TcpListener(IPAddress.Loopback, _port);
        listener.Start();
        listener.Stop();
    }

    [Fact]
    public async Task GivenNotStarted_WhenStopped_ThenNothingHappens()
    {
        await _service.StopAsync(CancellationToken.None);

        Assert.False(IsLoggedOn(_options));
    }

    private async Task LogOnAsync()
    {
        await _service.StartAsync(CancellationToken.None);
        _initiator.Start();
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && _initiator.IsLoggedOn), "Session did not log on.");
    }

    /// <summary>Sends the message and returns the only answer received.</summary>
    private async Task<QuickFix.Message> ExchangeAsync(QuickFix.Message message)
    {
        Assert.True(_initiator.Send(message));
        Assert.True(await WaitUntilAsync(() => !_initiator.ApplicationMessagesReceived.IsEmpty), "No answer received.");
        return Assert.Single(_initiator.ApplicationMessagesReceived);
    }

    public void Dispose()
    {
        _initiator.Stop();
        _initiator.Dispose();
        _service.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        _service.Dispose();
    }
}
