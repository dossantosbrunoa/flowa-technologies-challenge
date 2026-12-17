using QuickFix;

namespace OrderAccumulator.Infrastructure.Fix;

/// <summary>
/// QuickFIX/n callbacks for the OrderAccumulator session. Only the session layer is handled so far:
/// application messages (orders included) are refused until order processing is implemented.
/// </summary>
public sealed class FixAcceptorApplication(FixSessionState state, ILogger<FixAcceptorApplication> logger)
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
    public void FromApp(Message message, SessionID sessionID)
    {
        logger.LogWarning(
            "FIX session {SessionId} refused unsupported application message {MsgType}",
            sessionID, message.Header.GetString(QuickFix.Fields.Tags.MsgType));
        throw new UnsupportedMessageType();
    }
}
