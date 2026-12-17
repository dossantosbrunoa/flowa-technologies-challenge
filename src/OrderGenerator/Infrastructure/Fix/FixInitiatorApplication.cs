using QuickFix;

namespace OrderGenerator.Infrastructure.Fix;

/// <summary>
/// QuickFIX/n callbacks for the OrderGenerator session. Only the session layer is used so far:
/// no application messages are sent, and any received one is refused.
/// </summary>
public sealed class FixInitiatorApplication(FixSessionState state, ILogger<FixInitiatorApplication> logger)
    : IApplication
{
    public void OnCreate(SessionID sessionID) =>
        logger.LogInformation("FIX session {SessionId} created", sessionID);

    public void OnLogon(SessionID sessionID)
    {
        state.SetLoggedOn(true);
        logger.LogInformation("FIX session {SessionId} logged on", sessionID);
    }

    public void OnLogout(SessionID sessionID)
    {
        state.SetLoggedOn(false);
        logger.LogInformation("FIX session {SessionId} logged out", sessionID);
    }

    public void ToAdmin(Message message, SessionID sessionID)
    {
    }

    public void FromAdmin(Message message, SessionID sessionID)
    {
    }

    public void ToApp(Message message, SessionID sessionID)
    {
    }

    // QuickFIX/n answers UnsupportedMessageType with a BusinessMessageReject.
    public void FromApp(Message message, SessionID sessionID) => throw new UnsupportedMessageType();
}
