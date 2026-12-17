using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderAccumulator.Infrastructure.Fix;
using QuickFix.Fields;
using QuickFix.FIX44;
using static OrderAccumulator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderAccumulator.Tests.Infrastructure.Fix;

public class FixAcceptorHostedServiceTests : IDisposable
{
    private readonly int _port = GetFreePort();
    private readonly string _accumulatorCompId = UniqueCompId("ACC");
    private readonly string _generatorCompId = UniqueCompId("GEN");
    private readonly FixSessionState _state = new();
    private readonly FixAcceptorHostedService _service;
    private readonly TestFixInitiator _initiator;

    public FixAcceptorHostedServiceTests()
    {
        var options = new FixSessionOptions
        {
            AcceptHost = "127.0.0.1",
            Port = _port,
            SenderCompId = _accumulatorCompId,
            TargetCompId = _generatorCompId,
        };
        _service = new FixAcceptorHostedService(
            Options.Create(options),
            new FixAcceptorApplication(_state, NullLogger<FixAcceptorApplication>.Instance),
            NullLoggerFactory.Instance,
            NullLogger<FixAcceptorHostedService>.Instance);
        _initiator = new TestFixInitiator(_port, _generatorCompId, _accumulatorCompId);
    }

    [Fact]
    public async Task GivenRunningAcceptor_WhenInitiatorConnects_ThenSessionLogsOn()
    {
        await _service.StartAsync(CancellationToken.None);
        _initiator.Start();

        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn && _initiator.IsLoggedOn));
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenSeveralHeartbeatIntervalsElapse_ThenHeartbeatsKeepSessionAlive()
    {
        await _service.StartAsync(CancellationToken.None);
        _initiator.Start();
        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn));

        // The acceptor follows the heartbeat interval proposed in the initiator's Logon (1 s here).
        Assert.True(await WaitUntilAsync(() => _initiator.HeartbeatsReceived >= 2));
        Assert.True(_state.IsLoggedOn);
        Assert.True(_initiator.IsLoggedOn);
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenApplicationMessageArrives_ThenItIsRefusedWithBusinessMessageReject()
    {
        await _service.StartAsync(CancellationToken.None);
        _initiator.Start();
        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn && _initiator.IsLoggedOn));

        var order = new NewOrderSingle(
            new ClOrdID("TEST-1"),
            new Symbol("PETR4"),
            new Side(Side.BUY),
            new TransactTime(DateTime.UtcNow),
            new OrdType(OrdType.LIMIT))
        {
            OrderQty = new OrderQty(100),
            Price = new Price(35.50m),
        };
        Assert.True(_initiator.Send(order));

        Assert.True(await WaitUntilAsync(() => !_initiator.ApplicationMessagesReceived.IsEmpty));
        var reply = Assert.Single(_initiator.ApplicationMessagesReceived);
        Assert.Equal(MsgType.BUSINESS_MESSAGE_REJECT, reply.Header.GetString(Tags.MsgType));
        Assert.Equal(MsgType.NEWORDERSINGLE, reply.GetString(Tags.RefMsgType));
        Assert.Equal(BusinessRejectReason.UNSUPPORTED_MESSAGE_TYPE, reply.GetInt(Tags.BusinessRejectReason));
        Assert.True(_state.IsLoggedOn);
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenStopped_ThenLogoutIsSentAndPortIsReleased()
    {
        await _service.StartAsync(CancellationToken.None);
        _initiator.Start();
        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn && _initiator.IsLoggedOn), "Session did not log on.");

        await _service.StopAsync(CancellationToken.None);

        // QuickFIX/n logs the session out before closing the listening socket, so the initiator
        // (reconnecting every second) may log on again in between and receive a second Logout.
        var done = await WaitUntilAsync(() => _initiator.LogoutsReceived >= 1 && !_initiator.IsLoggedOn);
        Assert.True(done, $"logouts={_initiator.LogoutsReceived} loggedOn={_initiator.IsLoggedOn}");
        Assert.False(_state.IsLoggedOn);
        var listener = new TcpListener(IPAddress.Loopback, _port);
        listener.Start();
        listener.Stop();
    }

    [Fact]
    public async Task GivenNotStarted_WhenStopped_ThenNothingHappens()
    {
        await _service.StopAsync(CancellationToken.None);

        Assert.False(_state.IsLoggedOn);
    }

    public void Dispose()
    {
        _initiator.Stop();
        _initiator.Dispose();
        _service.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        _service.Dispose();
    }
}
