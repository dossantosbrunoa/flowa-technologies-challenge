namespace OrderAccumulator.Infrastructure.Fix;

/// <summary>
/// Tracks whether the FIX session is currently logged on.
/// </summary>
public sealed class FixSessionState
{
    private volatile bool _isLoggedOn;

    public bool IsLoggedOn => _isLoggedOn;

    internal void SetLoggedOn(bool value) => _isLoggedOn = value;
}
