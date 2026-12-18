using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderGenerator.Infrastructure.Fix.Sessions;
using OrderGenerator.Infrastructure.Options;
using OrderGenerator.Tests.Infrastructure.Fix;
using static OrderGenerator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderGenerator.Tests;

/// <summary>
/// Exercises the FIX initiator as composed by Program.cs, with the real configuration files.
/// </summary>
public class FixSessionHostTests
{
    [Fact]
    public async Task GivenConfiguredApplication_WhenAcceptorIsAvailable_ThenSessionLogsOnWithoutLoggingRawMessages()
    {
        var port = GetFreePort();
        var generatorCompId = UniqueCompId("GEN");
        var accumulatorCompId = UniqueCompId("ACC");
        var logs = new CapturingLoggerProvider();
        using var stores = new TemporaryDirectory();
        using var acceptor = new TestFixAcceptor(
            port, accumulatorCompId, generatorCompId, stores.Combine("accumulator"));
        acceptor.Start();

        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fix:Port"] = port.ToString(),
                ["Fix:SenderCompId"] = generatorCompId,
                ["Fix:TargetCompId"] = accumulatorCompId,
                ["Fix:HeartbeatIntervalSeconds"] = "1",
                ["Fix:FileStorePath"] = stores.Combine("generator"),
            }))
            .ConfigureLogging(logging => logging.AddProvider(logs)));

        // Resolving the services starts the host, including the FIX initiator.
        var options = factory.Services.GetRequiredService<IOptions<FixSessionOptions>>().Value;
        Assert.True(await WaitUntilAsync(() => IsLoggedOn(options) && acceptor.IsLoggedOn));
        Assert.True(await WaitUntilAsync(() => acceptor.HeartbeatsReceived >= 1));

        var entries = logs.Entries.ToArray();
        Assert.Contains(entries, e =>
            e.Category == typeof(FixInitiatorApplication).FullName && e.Message.Contains("logged on"));
        Assert.DoesNotContain(entries, e => e.Message.Contains("8=FIX.4.4"));
        Assert.DoesNotContain(entries, e => e.Category.StartsWith("QuickFix") && e.Level < LogLevel.Warning);

        acceptor.Stop();
    }

    [Fact]
    public void GivenInvalidFixPort_WhenStarting_ThenStartupFailsWithConfigurationMessage()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fix:Port"] = "0",
            })));

        var exception = Assert.Throws<OptionsValidationException>(() => factory.Services);
        Assert.Contains("Fix:Port must be between 1 and 65535.", exception.Failures);
    }

    [Fact]
    public void GivenInvalidResponseTimeout_WhenStarting_ThenStartupFailsWithConfigurationMessage()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fix:OrderResponseTimeoutSeconds"] = "0",
            })));

        var exception = Assert.Throws<OptionsValidationException>(() => factory.Services);
        Assert.Contains("Fix:OrderResponseTimeoutSeconds must be at least 1.", exception.Failures);
    }

    [Fact]
    public void GivenNoFileStorePath_WhenStarting_ThenStartupFailsWithConfigurationMessage()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fix:FileStorePath"] = "",
            })));

        var exception = Assert.Throws<OptionsValidationException>(() => factory.Services);
        Assert.Contains("Fix:FileStorePath is required.", exception.Failures);
    }

    private sealed record LogEntry(string Category, LogLevel Level, string Message);

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception)));
        }
    }
}
