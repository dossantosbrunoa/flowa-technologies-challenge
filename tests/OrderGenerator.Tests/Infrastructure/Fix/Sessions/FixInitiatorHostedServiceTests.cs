using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderGenerator.Infrastructure.Fix.Gateways;
using OrderGenerator.Infrastructure.Fix.Sessions;
using OrderGenerator.Infrastructure.Options;
using QuickFix.Fields;
using static OrderGenerator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderGenerator.Tests.Infrastructure.Fix.Sessions;

public class FixInitiatorHostedServiceTests : IDisposable
{
    private readonly int _port = GetFreePort();
    private readonly string _generatorCompId = UniqueCompId("GEN");
    private readonly string _accumulatorCompId = UniqueCompId("ACC");
    private readonly FixSessionOptions _options;
    private readonly TemporaryDirectory _stores = new();
    private FixInitiatorHostedService _service;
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
            FileStorePath = _stores.Combine("generator"),
        };
        _service = CreateService();
    }

    [Fact]
    public async Task GivenNoAcceptor_WhenStarted_ThenStartCompletesWithoutLoggingOn()
    {
        var stopwatch = Stopwatch.StartNew();
        await _service.StartAsync(CancellationToken.None);

        // Generous, as a loaded machine takes longer (5.4 s was measured with coverage and parallel
        // suites); waiting for an acceptor would never end.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"StartAsync took {stopwatch.Elapsed}.");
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
        first.Dispose(); // Releases the store, reopened by the second one.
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
    public async Task GivenStoredSession_WhenInitiatorRestarts_ThenItLogsOnContinuingTheSequence()
    {
        var acceptor = StartAcceptor();
        await _service.StartAsync(CancellationToken.None);
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && acceptor.IsLoggedOn));
        await _service.StopAsync(CancellationToken.None);
        _service.Dispose();
        Assert.True(await WaitUntilAsync(() => !acceptor.IsLoggedOn));
        var nextSeqNum = ReadNextSenderSeqNum(_options);
        acceptor.LogonsReceived.Clear();

        _service = CreateService();
        await _service.StartAsync(CancellationToken.None);

        Assert.True(await WaitUntilAsync(() => IsLoggedOn(_options) && acceptor.IsLoggedOn));
        var logon = Assert.Single(acceptor.LogonsReceived);
        Assert.True(nextSeqNum > 2, $"Next sequence number is {nextSeqNum}."); // At least Logon and Logout.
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

    private FixInitiatorHostedService CreateService()
    {
        var gateway = new OrderSubmissionGateway(
            Options.Create(_options), NullLogger<OrderSubmissionGateway>.Instance);
        return new FixInitiatorHostedService(
            Options.Create(_options),
            new FixInitiatorApplication(gateway, NullLogger<FixInitiatorApplication>.Instance),
            NullLoggerFactory.Instance,
            NullLogger<FixInitiatorHostedService>.Instance);
    }

    private TestFixAcceptor StartAcceptor()
    {
        var acceptor = new TestFixAcceptor(
            _port, _accumulatorCompId, _generatorCompId, _stores.Combine("accumulator"));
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
            acceptor.Dispose();
        }

        _stores.Dispose();
    }
}
