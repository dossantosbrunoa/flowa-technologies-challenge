namespace OrderGenerator.Infrastructure.Fix;

/// <summary>
/// Tracks whether the FIX session is currently logged on. Not exposed by the HTTP API.
/// </summary>
public sealed class FixSessionState
{
    private volatile bool _isLoggedOn;

    public bool IsLoggedOn => _isLoggedOn;

    internal void SetLoggedOn(bool value) => _isLoggedOn = value;
}
