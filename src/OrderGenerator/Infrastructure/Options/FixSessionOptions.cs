namespace OrderGenerator.Infrastructure.Options;

/// <summary>
/// FIX initiator settings bound from the "Fix" configuration section.
/// </summary>
public sealed class FixSessionOptions
{
    public const string SectionName = "Fix";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; }

    public string SenderCompId { get; set; } = string.Empty;

    public string TargetCompId { get; set; } = string.Empty;

    /// <summary>
    /// Directory where QuickFIX/n keeps the sequence numbers and the messages sent. A relative path
    /// starts at the working directory.
    /// </summary>
    public string FileStorePath { get; set; } = string.Empty;

    public int HeartbeatIntervalSeconds { get; set; }

    public int ReconnectIntervalSeconds { get; set; }

    /// <summary>How long to wait for the ExecutionReport before the order result is unknown.</summary>
    public int OrderResponseTimeoutSeconds { get; set; }
}
