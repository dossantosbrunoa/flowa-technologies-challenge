using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderGenerator.Infrastructure.Fix;
using static OrderGenerator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderGenerator.Tests.Infrastructure.Fix;

public class FixInitiatorHostedServiceTests : IDisposable
{
    private readonly int _port = GetFreePort();
    private readonly string _generatorCompId = UniqueCompId("GEN");
    private readonly string _accumulatorCompId = UniqueCompId("ACC");
    private readonly FixSessionState _state = new();
    private readonly FixInitiatorHostedService _service;
    private readonly List<TestFixAcceptor> _acceptors = [];

    public FixInitiatorHostedServiceTests()
    {
        var options = new FixSessionOptions
        {
            Host = "127.0.0.1",
            Port = _port,
            SenderCompId = _generatorCompId,
            TargetCompId = _accumulatorCompId,
            HeartbeatIntervalSeconds = 1,
            ReconnectIntervalSeconds = 1,
        };
        _service = new FixInitiatorHostedService(
            Options.Create(options),
            new FixInitiatorApplication(_state, NullLogger<FixInitiatorApplication>.Instance),
            NullLoggerFactory.Instance,
            NullLogger<FixInitiatorHostedService>.Instance);
    }

    [Fact]
    public async Task GivenNoAcceptor_WhenStarted_ThenStartCompletesWithoutLoggingOn()
    {
        var stopwatch = Stopwatch.StartNew();
        await _service.StartAsync(CancellationToken.None);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"StartAsync took {stopwatch.Elapsed}.");
        Assert.False(_state.IsLoggedOn);
    }

    [Fact]
    public async Task GivenInitiatorStartedFirst_WhenAcceptorBecomesAvailable_ThenSessionLogsOn()
    {
        await _service.StartAsync(CancellationToken.None);
        var acceptor = StartAcceptor();

        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn && acceptor.IsLoggedOn));
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenSeveralHeartbeatIntervalsElapse_ThenHeartbeatsKeepSessionAlive()
    {
        var acceptor = StartAcceptor();
        await _service.StartAsync(CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn));

        Assert.True(await WaitUntilAsync(() => acceptor.HeartbeatsReceived >= 2));
        Assert.True(_state.IsLoggedOn);
        Assert.True(acceptor.IsLoggedOn);
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenAcceptorRestarts_ThenInitiatorReconnects()
    {
        var first = StartAcceptor();
        await _service.StartAsync(CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn));

        first.Stop();
        Assert.True(await WaitUntilAsync(() => !_state.IsLoggedOn));

        var second = StartAcceptor();
        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn && second.IsLoggedOn));
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenStopped_ThenLogoutIsSentBeforeDisconnecting()
    {
        var acceptor = StartAcceptor();
        await _service.StartAsync(CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => _state.IsLoggedOn && acceptor.IsLoggedOn));

        var stopwatch = Stopwatch.StartNew();
        await _service.StopAsync(CancellationToken.None);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"StopAsync took {stopwatch.Elapsed}.");
        Assert.Equal(1, acceptor.LogoutsReceived);
        Assert.False(_state.IsLoggedOn);
        Assert.True(await WaitUntilAsync(() => !acceptor.IsLoggedOn));
    }

    [Fact]
    public async Task GivenNotStarted_WhenStopped_ThenNothingHappens()
    {
        await _service.StopAsync(CancellationToken.None);

        Assert.False(_state.IsLoggedOn);
    }

    private TestFixAcceptor StartAcceptor()
    {
        var acceptor = new TestFixAcceptor(_port, _accumulatorCompId, _generatorCompId);
        _acceptors.Add(acceptor);
        acceptor.Start();
        return acceptor;
    }

    public void Dispose()
    {
        _service.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        _service.Dispose();
        foreach (var acceptor in _acceptors)
        {
            acceptor.Stop();
            acceptor.Dispose();
        }
    }
}
