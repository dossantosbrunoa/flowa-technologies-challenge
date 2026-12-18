using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using QuickFix;
using QuickFix.Fields;
using QuickFix.Store;
using QuickFix.Transport;

namespace OrderAccumulator.Tests.Infrastructure.Fix;

/// <summary>
/// Counterparty for the acceptor tests: a plain QuickFIX/n initiator that records what it receives.
/// </summary>
internal sealed class TestFixInitiator : IApplication, IDisposable
{
    private readonly SocketInitiator _initiator;
    private int _heartbeatsReceived;
    private int _logoutsReceived;
    private volatile bool _isLoggedOn;

    public TestFixInitiator(int port, string senderCompId, string targetCompId, string storePath)
    {
        SessionId = new SessionID("FIX.4.4", senderCompId, targetCompId);

        var defaults = new SettingsDictionary();
        defaults.SetString(SessionSettings.CONNECTION_TYPE, "initiator");
        defaults.SetString(SessionSettings.SOCKET_CONNECT_HOST, "127.0.0.1");
        defaults.SetLong(SessionSettings.SOCKET_CONNECT_PORT, port);
        defaults.SetLong(SessionSettings.HEARTBTINT, 1);
        defaults.SetLong(SessionSettings.RECONNECT_INTERVAL, 1);
        defaults.SetBool(SessionSettings.NON_STOP_SESSION, true);
        defaults.SetBool(SessionSettings.USE_DATA_DICTIONARY, false);
        defaults.SetString(SessionSettings.FILE_STORE_PATH, storePath);

        var settings = new SessionSettings();
        settings.Set(defaults);
        settings.Set(SessionId, new SettingsDictionary());

        _initiator = new SocketInitiator(this, new FileStoreFactory(settings), settings, NullLoggerFactory.Instance, null);
    }

    public SessionID SessionId { get; }

    public bool IsLoggedOn => _isLoggedOn;

    public int HeartbeatsReceived => Volatile.Read(ref _heartbeatsReceived);

    public ConcurrentQueue<Message> LogonsReceived { get; } = new();

    public int LogoutsReceived => Volatile.Read(ref _logoutsReceived);

    public ConcurrentQueue<Message> ApplicationMessagesReceived { get; } = new();

    public void Start() => _initiator.Start();

    public void Stop() => _initiator.Stop();

    public void Dispose() => _initiator.Dispose();

    public bool Send(Message message) => Session.SendToTarget(message, SessionId);

    public void OnCreate(SessionID sessionID)
    {
    }

    public void OnLogon(SessionID sessionID) => _isLoggedOn = true;

    public void OnLogout(SessionID sessionID) => _isLoggedOn = false;

    public void ToAdmin(Message message, SessionID sessionID)
    {
    }

    public void FromAdmin(Message message, SessionID sessionID)
    {
        switch (message.Header.GetString(Tags.MsgType))
        {
            case MsgType.LOGON:
                LogonsReceived.Enqueue(message);
                break;
            case MsgType.HEARTBEAT:
                Interlocked.Increment(ref _heartbeatsReceived);
                break;
            case MsgType.LOGOUT:
                Interlocked.Increment(ref _logoutsReceived);
                break;
        }
    }

    public void ToApp(Message message, SessionID sessionID)
    {
    }

    public void FromApp(Message message, SessionID sessionID) => ApplicationMessagesReceived.Enqueue(message);
}
