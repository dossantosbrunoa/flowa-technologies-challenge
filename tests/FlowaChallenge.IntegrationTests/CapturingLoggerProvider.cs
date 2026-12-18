using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace FlowaChallenge.IntegrationTests;

/// <summary>Keeps what an application logs, across its restarts.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();

    public string[] Messages => _messages.ToArray();

    public string[] MessagesAbout(string orderId) =>
        Messages.Where(message => message.StartsWith($"Order {orderId}:")).ToArray();

    /// <summary>The FIX messages sent and received, when the application logs them.</summary>
    public RawFixMessage[] FixMessages =>
        Messages.Where(message => message.StartsWith("8=FIX.4.4")).Select(message => new RawFixMessage(message)).ToArray();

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

/// <summary>A FIX message as transmitted, read by tag.</summary>
internal sealed class RawFixMessage(string text)
{
    private readonly ILookup<string, string> _fields = text
        .Split('\u0001', StringSplitOptions.RemoveEmptyEntries)
        .Select(field => field.Split('=', 2))
        .ToLookup(parts => parts[0], parts => parts[1]);

    /// <summary>The value of the field, or null when it is absent.</summary>
    public string? this[int tag] => _fields[tag.ToString()].FirstOrDefault();

    public override string ToString() => text.Replace('\u0001', '|');
}
