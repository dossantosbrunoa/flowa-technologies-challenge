using OrderGenerator.Infrastructure.Fix.Gateways;
using QuickFix;
using QuickFix.FIX44;
using QuickFix.Fields;
using Message = QuickFix.Message;

namespace OrderGenerator.Infrastructure.Fix.Sessions;

/// <summary>
/// QuickFIX/n callbacks for the OrderGenerator session: delivers each answer to the
/// gateway, hands it each message sent and refuses any other application message.
/// </summary>
public sealed class FixInitiatorApplication(
    OrderSubmissionGateway gateway,
    ILogger<FixInitiatorApplication> logger) : IApplication
{
    public void OnCreate(SessionID sessionID) =>
        logger.LogInformation("FIX session {SessionId} created", sessionID);

    public void OnLogon(SessionID sessionID) =>
        logger.LogInformation("FIX session {SessionId} logged on", sessionID);

    public void OnLogout(SessionID sessionID)
    {
        logger.LogInformation("FIX session {SessionId} logged out", sessionID);
        gateway.HandleSessionLost();
    }

    public void ToAdmin(Message message, SessionID sessionID)
    {
    }

    public void FromAdmin(Message message, SessionID sessionID)
    {
        if (message.Header.GetString(Tags.MsgType) == MsgType.REJECT)
            LogRefusal(message, sessionID, "Reject");
    }

    public void ToApp(Message message, SessionID sessionID) => gateway.HandleSending(message);

    public void FromApp(Message message, SessionID sessionID)
    {
        switch (message)
        {
            case ExecutionReport report:
                gateway.HandleExecutionReport(report);
                break;
            case BusinessMessageReject reject:
                LogRefusal(message, sessionID, "BusinessMessageReject");
                gateway.HandleBusinessMessageReject(reject);
                break;
            default:
                // QuickFIX/n answers UnsupportedMessageType with a BusinessMessageReject.
                throw new UnsupportedMessageType();
        }
    }

    private void LogRefusal(Message message, SessionID sessionID, string kind) =>
        logger.LogWarning(
            "FIX session {SessionId}: the counterparty refused a message with {Kind} " +
            "(RefMsgType {RefMsgType}, RefSeqNum {RefSeqNum}, order {OrderId}, text {Text})",
            sessionID, kind, Read(message, Tags.RefMsgType), Read(message, Tags.RefSeqNum),
            Read(message, Tags.BusinessRejectRefID), Read(message, Tags.Text));

    private static string Read(Message message, int tag) =>
        message.IsSetField(tag) ? message.GetString(tag) : "(none)";
}
