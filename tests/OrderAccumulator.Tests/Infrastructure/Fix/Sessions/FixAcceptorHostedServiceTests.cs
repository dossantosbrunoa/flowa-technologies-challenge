using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Fix.Handlers;
using OrderAccumulator.Infrastructure.Fix.Sessions;
using OrderAccumulator.Infrastructure.Options;
using OrderAccumulator.Tests.Application.Services.Interfaces;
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
    private readonly TemporaryDirectory _stores = new();
    private FixAcceptorHostedService _service;
    private readonly TestFixInitiator _initiator;
    private readonly ServiceProvider _services;
    private Func<Order, OrderProcessingResult> _process = order => OrderProcessingResult.Accepted(order.Id);

    public FixAcceptorHostedServiceTests()
    {
        _options = new FixSessionOptions
        {
            AcceptHost = "127.0.0.1",
            Port = _port,
            SenderCompId = _accumulatorCompId,
            TargetCompId = _generatorCompId,
            FileStorePath = _stores.Combine("accumulator"),
        };
        _services = new ServiceCollection()
            .AddScoped<IOrderProcessingService>(_ => new StubOrderProcessingService(order => _process(order)))
            .BuildServiceProvider();
        _service = CreateService();
        _initiator = new TestFixInitiator(
            _port, _generatorCompId, _accumulatorCompId, _stores.Combine("generator"));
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
            return OrderProcessingResult.Accepted(order.Id);
        };
        await LogOnAsync();

        var reply = await ExchangeAsync(FixMessages.NewOrder());

        Assert.Equal(MsgType.EXECUTION_REPORT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal(FixMessages.ClOrdId, reply.GetString(Tags.ClOrdID));
        Assert.Equal("0", reply.GetString(Tags.ExecType));
        Assert.Equal("0", reply.GetString(Tags.OrdStatus));
        Assert.Equal(Guid.Parse(FixMessages.ClOrdId), processed?.ClOrdId);
        Assert.Equal(processed?.Id.ToString(), reply.GetString(Tags.OrderID));
    }

    [Fact]
    public async Task GivenProcessorRejects_WhenOrderArrives_ThenExecutionReportIsRejectedWithReason()
    {
        _process = order => OrderProcessingResult.Rejected(order.Id, RejectionReason.ExposureLimitExceeded);
        await LogOnAsync();

        var reply = await ExchangeAsync(FixMessages.NewOrder());

        Assert.Equal(MsgType.EXECUTION_REPORT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal(FixMessages.ClOrdId, reply.GetString(Tags.ClOrdID));
        Assert.Equal("8", reply.GetString(Tags.ExecType));
        Assert.Equal("8", reply.GetString(Tags.OrdStatus));
        Assert.Equal(OrdRejReason.ORDER_EXCEEDS_LIMIT, reply.GetInt(Tags.OrdRejReason));
        Assert.Equal("Financial exposure limit exceeded.", reply.GetString(Tags.Text));
    }

    [Fact]
    public async Task GivenIdentityConflict_WhenOrderArrives_ThenItIsRefusedWithoutStatingADecision()
    {
        _process = _ => OrderProcessingResult.IdentityConflict;
        await LogOnAsync();

        var reply = await ExchangeAsync(FixMessages.NewOrder());

        Assert.Equal(MsgType.BUSINESS_MESSAGE_REJECT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal(FixMessages.ClOrdId, reply.GetString(Tags.BusinessRejectRefID));
        Assert.Equal("ClOrdID already used by an order with other terms.", reply.GetString(Tags.Text));
    }

    [Fact]
    public async Task GivenUnknownSymbol_WhenOrderArrives_ThenItIsRejectedWithoutReachingTheProcessor()
    {
        var processed = false;
        _process = order =>
        {
            processed = true;
            return OrderProcessingResult.Accepted(order.Id);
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

    [Theory]
    [InlineData("ORDER-7")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task GivenInvalidClOrdId_WhenOrderArrives_ThenItIsRefusedWithoutReachingTheProcessor(string clOrdId)
    {
        var processed = false;
        _process = order =>
        {
            processed = true;
            return OrderProcessingResult.Accepted(order.Id);
        };
        await LogOnAsync();

        var reply = await ExchangeAsync(FixMessages.NewOrder(clOrdId));

        Assert.Equal(MsgType.BUSINESS_MESSAGE_REJECT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal(clOrdId, reply.GetString(Tags.BusinessRejectRefID));
        Assert.Equal("ClOrdID must be a non-empty GUID.", reply.GetString(Tags.Text));
        Assert.False(processed);
        FixMessages.AssertValidFix44(reply);
    }

    [Fact]
    public async Task GivenProcessingFails_WhenNextOrderArrives_ThenFailureIsReportedAndSessionKeepsWorking()
    {
        var failingId = Guid.NewGuid();
        var workingId = Guid.NewGuid().ToString();
        _process = order => order.ClOrdId == failingId
            ? throw new InvalidOperationException("internal detail")
            : OrderProcessingResult.Accepted(order.Id);
        await LogOnAsync();

        var failure = await ExchangeAsync(FixMessages.NewOrder(failingId.ToString()));

        Assert.Equal(MsgType.BUSINESS_MESSAGE_REJECT, failure.Header.GetString(Tags.MsgType));
        Assert.Equal(failingId.ToString(), failure.GetString(Tags.BusinessRejectRefID));
        Assert.Equal("The order could not be processed.", failure.GetString(Tags.Text));
        FixMessages.AssertValidFix44(failure);

        Assert.True(_initiator.Send(FixMessages.NewOrder(workingId)));
        Assert.True(await WaitUntilAsync(() => _initiator.ApplicationMessagesReceived.Count == 2));
        var reply = _initiator.ApplicationMessagesReceived.Last();
        Assert.Equal(workingId, reply.GetString(Tags.ClOrdID));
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
    public async Task GivenStoredSession_WhenAcceptorRestarts_ThenItLogsOnContinuingTheSequence()
    {
        await LogOnAsync();
        await ExchangeAsync(FixMessages.NewOrder());
        await _service.StopAsync(CancellationToken.None);
        _service.Dispose();
        Assert.True(await WaitUntilAsync(() => !_initiator.IsLoggedOn));
        var nextSeqNum = ReadNextSenderSeqNum(_options);
        _initiator.LogonsReceived.Clear();

        _service = CreateService();
        await _service.StartAsync(CancellationToken.None);

        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && _initiator.IsLoggedOn), "Session did not log on.");
        var logon = Assert.Single(_initiator.LogonsReceived);
        Assert.True(nextSeqNum > 3, $"Next sequence number is {nextSeqNum}."); // At least Logon, ExecutionReport and Logout.
        Assert.Equal(nextSeqNum, logon.Header.GetULong(Tags.MsgSeqNum));
        Assert.False(logon.IsSetField(Tags.ResetSeqNumFlag));
    }

    [Fact]
    public async Task GivenInaccessibleStore_WhenStarted_ThenStartFailsNamingThePath()
    {
        File.WriteAllText(_options.FileStorePath, "a file where the directory should be");

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => _service.StartAsync(CancellationToken.None));

        Assert.Contains(_options.FileStorePath, exception.Message);
    }

    [Fact]
    public async Task GivenNotStarted_WhenStopped_ThenNothingHappens()
    {
        await _service.StopAsync(CancellationToken.None);

        Assert.False(IsLoggedOn(_options));
    }

    private FixAcceptorHostedService CreateService()
    {
        return new FixAcceptorHostedService(
            Options.Create(_options),
            new FixAcceptorApplication(
                new NewOrderSingleHandler(
                    _services.GetRequiredService<IServiceScopeFactory>(),
                    NullLogger<NewOrderSingleHandler>.Instance),
                NullLogger<FixAcceptorApplication>.Instance),
            NullLoggerFactory.Instance,
            NullLogger<FixAcceptorHostedService>.Instance);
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
        _services.Dispose();
        _stores.Dispose();
    }
}
