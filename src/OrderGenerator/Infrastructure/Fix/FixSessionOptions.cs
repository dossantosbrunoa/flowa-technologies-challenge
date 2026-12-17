namespace OrderGenerator.Infrastructure.Fix;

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

    public int HeartbeatIntervalSeconds { get; set; }

    public int ReconnectIntervalSeconds { get; set; }
}
