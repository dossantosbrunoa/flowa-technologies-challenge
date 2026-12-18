namespace OrderAccumulator.Infrastructure.Options;

/// <summary>
/// FIX acceptor settings bound from the "Fix" configuration section. The heartbeat interval is
/// not configured here: the acceptor uses the one proposed by the initiator in its Logon.
/// </summary>
public sealed class FixSessionOptions
{
    public const string SectionName = "Fix";

    public string AcceptHost { get; set; } = string.Empty;

    public int Port { get; set; }

    public string SenderCompId { get; set; } = string.Empty;

    public string TargetCompId { get; set; } = string.Empty;
}
