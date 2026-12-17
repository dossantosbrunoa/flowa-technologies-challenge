namespace OrderGenerator.Infrastructure.Simulation;

/// <summary>Local configuration of the simulated order processing (Development only).</summary>
public sealed class OrderSimulationOptions
{
    public const string SectionName = "OrderSimulation";

    public const int MaxDelayMilliseconds = 10_000;

    /// <summary>Accepted, Rejected, Unavailable or Timeout. Missing or invalid values behave as Unavailable.</summary>
    public string? Outcome { get; set; }

    /// <summary>Artificial delay before answering, clamped to 0..<see cref="MaxDelayMilliseconds"/>.</summary>
    public int DelayMilliseconds { get; set; }
}
