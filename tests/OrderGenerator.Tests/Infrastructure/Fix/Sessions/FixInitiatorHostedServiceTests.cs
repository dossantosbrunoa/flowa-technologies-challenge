using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderGenerator.Infrastructure.Fix.Gateways;
using OrderGenerator.Infrastructure.Fix.Sessions;
using OrderGenerator.Infrastructure.Options;
using static OrderGenerator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderGenerator.Tests.Infrastructure.Fix.Sessions;

public class FixInitiatorHostedServiceTests : IDisposable
{
    private readonly int _port = GetFreePort();
    private readonly string _generatorCompId = UniqueCompId("GEN");
    private readonly string _accumulatorCompId = UniqueCompId("ACC");
    private readonly FixSessionOptions _options;
    private readonly FixInitiatorHostedService _service;
    private readonly List<TestFixAcceptor> _acceptors = [];

    public FixInitiatorHostedServiceTests()
    {
        _options = new FixSessionOptions
        {
            Host = "127.0.0.1",
            Port = _port,
            SenderCompId = _generatorCompId,
            TargetCompId = _accumulatorCompId,
            HeartbeatIntervalSeconds = 1,
            ReconnectIntervalSeconds = 1,
        };
        var gateway = new OrderSubmissionGateway(
            Options.Create(_options), NullLogger<OrderSubmissionGateway>.Instance);
        _service = new FixInitiatorHostedService(
            Options.Create(_options),
            new FixInitiatorApplication(gateway, NullLogger<FixInitiatorApplication>.Instance),
            NullLoggerFactory.Instance,
            NullLogger<FixInitiatorHostedService>.Instance);
    }

    [Fact]
    public async Task GivenNoAcceptor_WhenStarted_ThenStartCompletesWithoutLoggingOn()
    {
        var stopwatch = Stopwatch.StartNew();
        await _service.StartAsync(CancellationToken.None);

        // Generous, as a loaded machine takes longer; waiting for an acceptor would never end.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"StartAsync took {stopwatch.Elapsed}.");
        Assert.False(IsLoggedOn(_options));
    }

    [Fact]
    public async Task GivenInitiatorStartedFirst_WhenAcceptorBecomesAvailable_ThenSessionLogsOn()
    {
        await _service.StartAsync(CancellationToken.None);
        var acceptor = StartAcceptor();

        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && acceptor.IsLoggedOn));
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenSeveralHeartbeatIntervalsElapse_ThenHeartbeatsKeepSessionAlive()
    {
        var acceptor = StartAcceptor();
        await _service.StartAsync(CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options)));

        Assert.True(await WaitUntilAsync(() => acceptor.HeartbeatsReceived >= 2));
        Assert.True(IsLoggedOn(_options));
        Assert.True(acceptor.IsLoggedOn);
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenAcceptorRestarts_ThenInitiatorReconnects()
    {
        var first = StartAcceptor();
        await _service.StartAsync(CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options)));

        first.Stop();
        Assert.True(await WaitUntilAsync(() => !IsLoggedOn(_options)));

        var second = StartAcceptor();
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && second.IsLoggedOn));
    }

    [Fact]
    public async Task GivenLoggedOnSession_WhenStopped_ThenLogoutIsSentBeforeDisconnecting()
    {
        var acceptor = StartAcceptor();
        await _service.StartAsync(CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && acceptor.IsLoggedOn));

        var stopwatch = Stopwatch.StartNew();
        await _service.StopAsync(CancellationToken.None);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"StopAsync took {stopwatch.Elapsed}.");
        Assert.Equal(1, acceptor.LogoutsReceived);
        Assert.False(IsLoggedOn(_options));
        Assert.True(await WaitUntilAsync(() => !acceptor.IsLoggedOn));
    }

    [Fact]
    public async Task GivenNotStarted_WhenStopped_ThenNothingHappens()
    {
        await _service.StopAsync(CancellationToken.None);

        Assert.False(IsLoggedOn(_options));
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
