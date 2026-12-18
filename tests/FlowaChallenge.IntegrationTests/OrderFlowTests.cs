using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderAccumulator.Application.Extensions;
using OrderAccumulator.Infrastructure.Extensions;
using OrderAccumulator.Infrastructure.Persistence.Contexts;
using QuickFix;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Runs both applications in this process, connected by a real FIX session: each test posts orders
/// to the OrderGenerator API and checks the answer given by the OrderAccumulator, which saves them in
/// a real PostgreSQL.
/// </summary>
[Trait("Category", "Database")]
public sealed class OrderFlowTests : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly int _port = GetFreePort();
    // QuickFIX/n keeps a process-wide session registry: CompIDs must be unique per test.
    private readonly string _generatorCompId = $"GEN_{Guid.NewGuid():N}";
    private readonly string _accumulatorCompId = $"ACC_{Guid.NewGuid():N}";
    private readonly CapturingLoggerProvider _generatorLogs = new();
    private readonly CapturingLoggerProvider _accumulatorLogs = new();
    private readonly WebApplicationFactory<Program> _generator;
    private readonly string _connectionString;
    private IHost? _accumulator;

    public OrderFlowTests(PostgresFixture postgres)
    {
        _connectionString = postgres.NewDatabase();
        _generator = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fix:Port"] = _port.ToString(),
                ["Fix:SenderCompId"] = _generatorCompId,
                ["Fix:TargetCompId"] = _accumulatorCompId,
                ["Fix:ReconnectIntervalSeconds"] = "1",
            }))
            .ConfigureLogging(logging => logging.AddProvider(_generatorLogs)));
    }

    [Fact]
    public async Task GivenOrdersUpToTheExactLimit_WhenPostingMore_ThenOnlyTheOneExceedingItIsRejected()
    {
        await StartAccumulatorAsync();
        using var client = await CreateLoggedOnClientAsync();

        // 4 x 50,000 x 500.00 = 100,000,000.00
        for (var i = 0; i < 4; i++)
            await AssertAnswerAsync(client, "Buy", 50_000, 500m, "Accepted", "Order accepted successfully.");
        var rejectedId = await AssertAnswerAsync(
            client, "Buy", 1, 0.01m, "Rejected", "Financial exposure limit exceeded.");
        await AssertAnswerAsync(client, "Sell", 1, 0.01m, "Accepted", "Order accepted successfully.");

        var rejectedOrderId = await ReadOrderIdAsync(Guid.Parse(rejectedId));
        Assert.Contains(_generatorLogs.MessagesAbout(rejectedId), message =>
            message.Contains("ExecutionReport Rejected received")
            && message.Contains("text Financial exposure limit exceeded.")
            && message.Contains($"(OrderID {rejectedOrderId},"));
        Assert.Equal((99_999_999.99m, 6), await ReadSavedAsync());
    }

    [Fact]
    public async Task GivenAcceptedOrder_WhenReadingLogs_ThenEveryStepCarriesItsIdWithoutRawMessages()
    {
        await StartAccumulatorAsync();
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
            message => Assert.Contains("decision Accepted (reason none, PETR4 exposure 35500.00)", message),
            message => Assert.Contains("sending ExecutionReport New", message));
        Assert.DoesNotContain(_generatorLogs.Messages, message => message.Contains("8=FIX.4.4"));
    }

    [Fact]
    public async Task GivenConcurrentOrders_WhenPosting_ThenEachGetsItsOwnAnswer()
    {
        await StartAccumulatorAsync();
        using var client = await CreateLoggedOnClientAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PostOrderAsync(client)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var ids = await Task.WhenAll(responses.Select(async response =>
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetString()!));
        Assert.Equal(20, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal(3, _accumulatorLogs.MessagesAbout(id).Length));
        Assert.Equal((20 * 35_500m, 20), await ReadSavedAsync());
    }

    [Fact]
    public async Task GivenAccumulatorStopsAndRestarts_WhenPosting_ThenReturns503AndThenKeepsAccumulating()
    {
        await StartAccumulatorAsync();
        using var client = await CreateLoggedOnClientAsync();
        using var first = await PostOrderAsync(client);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        await StopAccumulatorAsync();
        await WaitForSessionAsync(loggedOn: false);
        using var unavailable = await PostOrderAsync(client);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);

        await StartAccumulatorAsync();
        await WaitForSessionAsync(loggedOn: true);
        using var answered = await PostOrderAsync(client);
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        Assert.Equal((71_000m, 2), await ReadSavedAsync());
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _generator.DisposeAsync();
        await StopAccumulatorAsync();
    }

    private async Task StartAccumulatorAsync()
    {
        // Configured in memory only: the output folder holds the appsettings.json of both applications.
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Fix:AcceptHost"] = "127.0.0.1",
            ["Fix:Port"] = _port.ToString(),
            ["Fix:SenderCompId"] = _accumulatorCompId,
            ["Fix:TargetCompId"] = _generatorCompId,
            ["Database:ConnectionString"] = _connectionString,
        });
        builder.Logging.AddProvider(_accumulatorLogs);
        builder.Services
            .AddOrderProcessing()
            .AddPersistence(builder.Configuration)
            .AddFixAcceptor(builder.Configuration);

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
        while (IsLoggedOn(sessionId) != loggedOn)
            await Task.Delay(50, timeout.Token);
    }

    private static bool IsLoggedOn(SessionID sessionId)
    {
        var session = Session.LookupSession(sessionId);
        return session != null && session.IsLoggedOn;
    }

    private static Task<HttpResponseMessage> PostOrderAsync(
        HttpClient client, string side = "Buy", int quantity = 1000, decimal price = 35.50m) =>
        client.PostAsJsonAsync("/api/orders", new { symbol = "PETR4", side, quantity, price });

    private static async Task<string> AssertAnswerAsync(
        HttpClient client, string side, int quantity, decimal price, string expectedStatus, string expectedMessage)
    {
        using var response = await PostOrderAsync(client, side, quantity, price);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedStatus, body.GetProperty("status").GetString());
        Assert.Equal(expectedMessage, body.GetProperty("message").GetString());
        return body.GetProperty("orderId").GetString()!;
    }

    /// <summary>Reads the identifier the OrderAccumulator gave to the order.</summary>
    private async Task<Guid> ReadOrderIdAsync(Guid clOrdId)
    {
        await using var context = CreateContext();
        return (await context.Orders.SingleAsync(order => order.ClOrdId == clOrdId)).Id;
    }

    /// <summary>Reads the PETR4 exposure and how many orders were saved.</summary>
    private async Task<(decimal Exposure, int Orders)> ReadSavedAsync()
    {
        await using var context = CreateContext();
        var exposure = await context.FinancialExposures.SingleAsync(
            e => e.Symbol == OrderAccumulator.Domain.Orders.Symbol.PETR4);
        return (exposure.CurrentExposure, await context.Orders.CountAsync());
    }

    private OrderAccumulatorDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<OrderAccumulatorDbContext>().UseNpgsql(_connectionString).Options);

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
