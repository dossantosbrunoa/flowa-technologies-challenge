using OrderAccumulator.Infrastructure.Fix.Handlers;
using QuickFix;
using QuickFix.Fields;
using QuickFix.FIX44;
using Message = QuickFix.Message;

namespace OrderAccumulator.Infrastructure.Fix.Sessions;

/// <summary>
/// QuickFIX/n callbacks for the OrderAccumulator session: delivers each NewOrderSingle to
/// its handler and refuses any other application message.
/// </summary>
public sealed class FixAcceptorApplication(
    NewOrderSingleHandler newOrderSingleHandler,
    ILogger<FixAcceptorApplication> logger) : IApplication
{
    public void OnCreate(SessionID sessionID) =>
        logger.LogInformation("FIX session {SessionId} created", sessionID);

    public void OnLogon(SessionID sessionID) =>
        logger.LogInformation("FIX session {SessionId} logged on", sessionID);

    public void OnLogout(SessionID sessionID) =>
        logger.LogInformation("FIX session {SessionId} logged out", sessionID);

    public void ToAdmin(Message message, SessionID sessionID)
    {
    }

    public void FromAdmin(Message message, SessionID sessionID)
    {
    }

    public void ToApp(Message message, SessionID sessionID)
    {
    }

    public void FromApp(Message message, SessionID sessionID)
    {
        if (message is not NewOrderSingle order)
        {
            logger.LogWarning(
                "FIX session {SessionId} refused unsupported application message {MsgType}",
                sessionID, message.Header.GetString(Tags.MsgType));
            // QuickFIX/n answers UnsupportedMessageType with a BusinessMessageReject.
            throw new UnsupportedMessageType();
        }

        newOrderSingleHandler.Handle(order, sessionID);
    }
}
