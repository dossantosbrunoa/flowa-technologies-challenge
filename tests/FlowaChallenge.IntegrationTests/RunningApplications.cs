using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Controllers.Extensions;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Extensions;
using OrderAccumulator.Infrastructure.Persistence.Contexts;
using OrderGenerator.Controllers;
using QuickFix;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Both applications in this process, connected by a real FIX session. Each one can be stopped and
/// started again on the same session store, and the OrderAccumulator can also crash at a chosen moment.
/// </summary>
internal sealed class RunningApplications : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly string _connectionString;
    private readonly string _stores = Directory.CreateTempSubdirectory("flowa-fix-").FullName;
    private readonly int _accumulatorPort = GetFreePort();
    private readonly InterruptibleConnection _connection;
    // Both applications have a public Program, so a type of the OrderGenerator identifies it.
    private WebApplicationFactory<OrdersController>? _generator;
    private HttpClient? _client;
    private IHost? _accumulator;
    private string _accumulatorStore = "accumulator";
    private volatile bool _hasCrashed;

    public RunningApplications(string connectionString)
    {
        _connectionString = connectionString;
        _connection = new InterruptibleConnection(_accumulatorPort);
    }

    // QuickFIX/n keeps a process-wide session registry: CompIDs must be unique per test.
    public string GeneratorCompId { get; } = $"GEN_{Guid.NewGuid():N}";

    public string AccumulatorCompId { get; } = $"ACC_{Guid.NewGuid():N}";

    /// <summary>Follows the levels of the OrderGenerator's appsettings.json.</summary>
    public CapturingLoggerProvider GeneratorLogs { get; } = new();

    /// <summary>Every level, so it includes the FIX messages sent and received.</summary>
    public CapturingLoggerProvider AccumulatorLogs { get; } = new();

    /// <summary>Called on the FIX session thread when an order arrives, before it is processed.</summary>
    public Action BeforeProcessing { get; set; } = () => { };

    /// <summary>Called on the FIX session thread after the commit, before the answer is sent.</summary>
    public Action AfterCommit { get; set; } = () => { };

    public async Task StartAsync()
    {
        await StartAccumulatorAsync();
        StartGenerator();
        await WaitForSessionAsync(loggedOn: true);
    }

    public void StartGenerator()
    {
        _generator = new WebApplicationFactory<OrdersController>().WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fix:Port"] = _connection.Port.ToString(),
                ["Fix:SenderCompId"] = GeneratorCompId,
                ["Fix:TargetCompId"] = AccumulatorCompId,
                ["Fix:ReconnectIntervalSeconds"] = "1",
                // The first order is slow on a loaded machine. A lost session still answers at once.
                ["Fix:OrderResponseTimeoutSeconds"] = "60",
                ["Fix:FileStorePath"] = Path.Combine(_stores, "generator"),
            }))
            .ConfigureLogging(logging => logging.AddProvider(GeneratorLogs)));
        _client = _generator.CreateClient();
    }

    public async Task StopGeneratorAsync()
    {
        if (_generator is null)
            return;

        await _generator.DisposeAsync();
        _generator = null;
        // WebApplicationFactory may stop the host twice at once, and the second stop returns while the
        // first is still closing the store.
        await WaitUntilAsync(() => IsReleased(Path.Combine(_stores, "generator")), "The generator kept its store open.");
    }

    /// <summary>
    /// Starts the OrderAccumulator on the same FIX port as before. The port is free while the application is
    /// stopped, and an outgoing connection of another test may take it for a moment, so starting is retried.
    /// </summary>
    public async Task StartAccumulatorAsync()
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (true)
        {
            var application = BuildAccumulator();
            try
            {
                await application.StartAsync();
                _accumulator = application;
                return;
            }
            catch (SocketException exception)
                when (exception.SocketErrorCode == SocketError.AddressAlreadyInUse && !timeout.IsCancellationRequested)
            {
                await application.DisposeAsync();
                await Task.Delay(200);
            }
            catch
            {
                // Releases the session store, so that disposing removes the stores and reports only this error.
                await application.DisposeAsync();
                throw;
            }
        }
    }

    private WebApplication BuildAccumulator()
    {
        // Configured in memory only: the output folder holds the appsettings.json of both applications.
        // The name tells MVC where the controllers are.
        var builder = WebApplication.CreateEmptyBuilder(
            new WebApplicationOptions { ApplicationName = typeof(OrderProcessingService).Assembly.GetName().Name });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Fix:AcceptHost"] = "127.0.0.1",
            ["Fix:Port"] = _accumulatorPort.ToString(),
            ["Fix:SenderCompId"] = AccumulatorCompId,
            ["Fix:TargetCompId"] = GeneratorCompId,
            ["Fix:FileStorePath"] = Path.Combine(_stores, _accumulatorStore),
            ["Database:ConnectionString"] = _connectionString,
        });
        builder.Logging.AddProvider(AccumulatorLogs);
        builder.Services
            .AddOrderAccumulatorApi()
            .AddOrderAccumulator(builder.Configuration)
            .AddScoped<IOrderProcessingService>(provider => new ObservedOrderProcessingService(
                this, ActivatorUtilities.CreateInstance<OrderProcessingService>(provider)));

        var application = builder.Build();
        application.MapControllers();
        return application;
    }

    public async Task StopAccumulatorAsync()
    {
        if (_accumulator is null)
            return;

        await _accumulator.StopAsync();
        _accumulator.Dispose();
        _accumulator = null;
    }

    public void CutConnection() => _connection.Cut();

    public void RestoreConnection() => _connection.Restore();

    /// <summary>
    /// From <see cref="BeforeProcessing"/> or <see cref="AfterCommit"/>, ends the OrderAccumulator as a
    /// killed process would: the store stays as it is now and nothing else is sent or processed.
    /// </summary>
    public void CrashAccumulator()
    {
        _connection.Cut();
        CopyOpenFiles(Path.Combine(_stores, _accumulatorStore), Path.Combine(_stores, "accumulator-crashed"));
        _hasCrashed = true;
        throw new InvalidOperationException("Simulated crash.");
    }

    /// <summary>Starts a new OrderAccumulator from what the crashed one left on disk.</summary>
    public async Task RestartCrashedAccumulatorAsync()
    {
        await WaitUntilAsync(() => _hasCrashed, "The OrderAccumulator did not crash.");
        await StopAccumulatorAsync();
        _accumulatorStore = "accumulator-crashed";
        _hasCrashed = false;
        await StartAccumulatorAsync();
        _connection.Restore();
    }

    public async Task WaitForSessionAsync(bool loggedOn)
    {
        var sessionId = new SessionID("FIX.4.4", GeneratorCompId, AccumulatorCompId);
        await WaitUntilAsync(() =>
        {
            var session = Session.LookupSession(sessionId);
            return (session != null && session.IsLoggedOn) == loggedOn;
        }, $"The session did not become {(loggedOn ? "logged on" : "logged out")}.");
    }

    public static async Task WaitUntilAsync(Func<bool> condition, string failure)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            Assert.False(timeout.IsCancellationRequested, failure);
            await Task.Delay(50);
        }
    }

    /// <summary>Posts an order; without a key, a new one is used.</summary>
    public Task<HttpResponseMessage> PostOrderAsync(
        string side = "Buy", int quantity = 1000, decimal price = 35.50m, Guid? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = JsonContent.Create(new { symbol = "PETR4", side, quantity, price }),
        };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return _client!.SendAsync(request);
    }

    /// <summary>Posts an order, checks the HTTP status and returns the order identifier, when there is one.</summary>
    public async Task<string?> PostOrderAsync(HttpStatusCode expectedStatus, int quantity = 1000, decimal price = 35.50m)
    {
        using var response = await PostOrderAsync("Buy", quantity, price);

        Assert.Equal(expectedStatus, response.StatusCode);
        return await ReadOrderIdAsync(response);
    }

    public static async Task<string?> ReadOrderIdAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.TryGetProperty("orderId", out var orderId) ? orderId.GetString() : null;
    }

    /// <summary>Gets the exposures from the OrderAccumulator API, as a client sees them.</summary>
    public async Task<JsonElement[]> GetExposuresAsync()
    {
        using var client = _accumulator!.GetTestClient();
        return (await client.GetFromJsonAsync<JsonElement[]>("/api/exposures"))!;
    }

    /// <summary>Gets one page of the orders from the OrderAccumulator API, with the given query string.</summary>
    public async Task<JsonElement> GetOrdersAsync(string query = "")
    {
        using var client = _accumulator!.GetTestClient();
        return await client.GetFromJsonAsync<JsonElement>($"/api/orders{query}");
    }

    /// <summary>Reads the saved orders and the PETR4 exposure.</summary>
    public async Task<(decimal Exposure, Order[] Orders)> ReadSavedAsync()
    {
        await using var context = new OrderAccumulatorDbContext(
            new DbContextOptionsBuilder<OrderAccumulatorDbContext>().UseNpgsql(_connectionString).Options);
        var exposure = await context.FinancialExposures.SingleAsync(
            e => e.Symbol == OrderAccumulator.Domain.Orders.Symbol.PETR4);
        return (exposure.CurrentExposure, await context.Orders.ToArrayAsync());
    }

    public async ValueTask DisposeAsync()
    {
        await StopGeneratorAsync();
        await StopAccumulatorAsync();
        _connection.Dispose();
        Directory.Delete(_stores, recursive: true);
    }

    /// <summary>
    /// A loopback port that is free now, taken outside the ephemeral ranges (Windows 49152–65535,
    /// Linux 32768–60999). The OS and Docker take ports from those ranges for outgoing connections and
    /// published containers, so a port chosen there could be taken before the test listens on it.
    /// </summary>
    private static int GetFreePort()
    {
        for (var attempt = 1; ; attempt++)
        {
            var port = Random.Shared.Next(20_000, 32_768);
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                listener.Stop();
                return port;
            }
            catch (SocketException) when (attempt < 100)
            {
            }
        }
    }

    private static void CopyOpenFiles(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var path in Directory.GetFiles(source))
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var output = File.Create(Path.Combine(target, Path.GetFileName(path)));
            input.CopyTo(output);
        }
    }

    private static bool IsReleased(string directory)
    {
        try
        {
            foreach (var path in Directory.GetFiles(directory))
                new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private sealed class ObservedOrderProcessingService(RunningApplications applications, OrderProcessingService inner)
        : IOrderProcessingService
    {
        public OrderProcessingResult Process(Order order)
        {
            // A dead process handles nothing, even what had already reached its socket.
            if (applications._hasCrashed)
                throw new InvalidOperationException("Simulated crash.");

            applications.BeforeProcessing();
            var result = inner.Process(order);
            applications.AfterCommit();
            return result;
        }
    }
}
