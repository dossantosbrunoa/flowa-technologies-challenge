using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderAccumulator.Application.Extensions;
using OrderAccumulator.Infrastructure.Extensions;
using QuickFix;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Runs both applications in this process, connected by a real FIX session: each test posts orders
/// to the OrderGenerator API and checks the answer given by the OrderAccumulator.
/// </summary>
public sealed class OrderFlowTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly int _port = GetFreePort();
    // QuickFIX/n keeps a process-wide session registry: CompIDs must be unique per test.
    private readonly string _generatorCompId = $"GEN_{Guid.NewGuid():N}";
    private readonly string _accumulatorCompId = $"ACC_{Guid.NewGuid():N}";
    private readonly CapturingLoggerProvider _generatorLogs = new();
    private readonly CapturingLoggerProvider _accumulatorLogs = new();
    private readonly WebApplicationFactory<Program> _generator;
    private IHost? _accumulator;

    public OrderFlowTests()
    {
        _generator = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fix:Port"] = _port.ToString(),
                ["Fix:SenderCompId"] = _generatorCompId,
                ["Fix:TargetCompId"] = _accumulatorCompId,
                ["Fix:HeartbeatIntervalSeconds"] = "1",
                ["Fix:ReconnectIntervalSeconds"] = "1",
            }))
            .ConfigureLogging(logging => logging.AddProvider(_generatorLogs)));
    }

    [Theory]
    [InlineData("Accepted", "Order accepted successfully.", "text (none)")]
    [InlineData("Rejected", "Order rejected by the order processor.", "text Provisional rejection: exposure is not evaluated yet.")]
    public async Task GivenBothApplications_WhenPostingOrder_ThenApiReturnsTheAccumulatorAnswer(
        string outcome, string expectedMessage, string expectedLogText)
    {
        await StartAccumulatorAsync(outcome);
        using var client = await CreateLoggedOnClientAsync();

        using var response = await PostOrderAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(outcome, body.GetProperty("status").GetString());
        Assert.Equal(expectedMessage, body.GetProperty("message").GetString());
        var logs = _generatorLogs.MessagesAbout(body.GetProperty("orderId").GetString()!);
        Assert.Contains(logs, message =>
            message.Contains($"ExecutionReport {outcome} received") && message.Contains(expectedLogText));
    }

    [Fact]
    public async Task GivenAcceptedOrder_WhenReadingLogs_ThenEveryStepCarriesItsIdWithoutRawMessages()
    {
        await StartAccumulatorAsync("Accepted");
        using var client = await CreateLoggedOnClientAsync();

        using var response = await PostOrderAsync(client);

        var orderId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetString();
        Assert.Collection(
            _generatorLogs.MessagesAbout(orderId!),
            message => Assert.Contains("received (Buy 1000 PETR4 at 35.50)", message),
            message => Assert.Contains("sending NewOrderSingle", message),
            message => Assert.Contains("ExecutionReport Accepted received", message),
            message => Assert.Contains("submission finished as Accepted", message));
        Assert.Collection(
            _accumulatorLogs.MessagesAbout(orderId!),
            message => Assert.Contains("NewOrderSingle received (Buy 1000 PETR4 at 35.50)", message),
            message => Assert.Contains("provisional decision Accepted (exposure limit not evaluated)", message),
            message => Assert.Contains("sending ExecutionReport New", message));
        Assert.DoesNotContain(_generatorLogs.Messages, message => message.Contains("8=FIX.4.4"));
    }

    [Fact]
    public async Task GivenConcurrentOrders_WhenPosting_ThenEachGetsItsOwnAnswer()
    {
        await StartAccumulatorAsync("Accepted");
        using var client = await CreateLoggedOnClientAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PostOrderAsync(client)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var ids = await Task.WhenAll(responses.Select(async response =>
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetString()!));
        Assert.Equal(20, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal(3, _accumulatorLogs.MessagesAbout(id).Length));
    }

    [Fact]
    public async Task GivenAccumulatorStopsAndRestarts_WhenPosting_ThenReturns503AndThenAnswersAgain()
    {
        await StartAccumulatorAsync("Accepted");
        using var client = await CreateLoggedOnClientAsync();

        await StopAccumulatorAsync();
        await WaitForSessionAsync(loggedOn: false);
        using var unavailable = await PostOrderAsync(client);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);

        await StartAccumulatorAsync("Accepted");
        await WaitForSessionAsync(loggedOn: true);
        using var answered = await PostOrderAsync(client);
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _generator.DisposeAsync();
        await StopAccumulatorAsync();
    }

    private async Task StartAccumulatorAsync(string outcome)
    {
        // Configured in memory only: the output folder holds the appsettings.json of both applications.
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Fix:AcceptHost"] = "127.0.0.1",
            ["Fix:Port"] = _port.ToString(),
            ["Fix:SenderCompId"] = _accumulatorCompId,
            ["Fix:TargetCompId"] = _generatorCompId,
            ["ProvisionalOrderResponse:Outcome"] = outcome,
        });
        builder.Logging.AddProvider(_accumulatorLogs);
        builder.Services.AddOrderProcessing(builder.Configuration).AddFixAcceptor(builder.Configuration);

        _accumulator = builder.Build();
        await _accumulator.StartAsync();
    }

    private async Task StopAccumulatorAsync()
    {
        if (_accumulator is null)
            return;

        await _accumulator.StopAsync();
        _accumulator.Dispose();
        _accumulator = null;
    }

    private async Task<HttpClient> CreateLoggedOnClientAsync()
    {
        var client = _generator.CreateClient();
        await WaitForSessionAsync(loggedOn: true);
        return client;
    }

    private async Task WaitForSessionAsync(bool loggedOn)
    {
        var sessionId = new SessionID("FIX.4.4", _generatorCompId, _accumulatorCompId);
        using var timeout = new CancellationTokenSource(Timeout);
        while ((Session.LookupSession(sessionId) is { IsLoggedOn: true }) != loggedOn)
            await Task.Delay(50, timeout.Token);
    }

    private static Task<HttpResponseMessage> PostOrderAsync(HttpClient client) =>
        client.PostAsJsonAsync("/api/orders", new { symbol = "PETR4", side = "Buy", quantity = 1000, price = 35.50m });

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public string[] Messages => _messages.ToArray();

        public string[] MessagesAbout(string orderId) =>
            Messages.Where(message => message.StartsWith($"Order {orderId}:")).ToArray();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                messages.Enqueue(formatter(state, exception));
        }
    }
}
