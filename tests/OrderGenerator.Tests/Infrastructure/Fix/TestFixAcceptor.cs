using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using QuickFix;
using QuickFix.Fields;
using QuickFix.FIX44;
using QuickFix.Store;
using Message = QuickFix.Message;

namespace OrderGenerator.Tests.Infrastructure.Fix;

/// <summary>
/// Counterparty for the initiator tests: a plain QuickFIX/n acceptor that records what it receives.
/// </summary>
internal sealed class TestFixAcceptor : IApplication, IDisposable
{
    private readonly ThreadedSocketAcceptor _acceptor;
    private readonly SessionID _sessionId;
    private int _heartbeatsReceived;
    private int _logoutsReceived;
    private int _otherMessagesReceived;
    private volatile bool _isLoggedOn;

    public TestFixAcceptor(int port, string senderCompId, string targetCompId, string storePath)
    {
        _sessionId = new SessionID("FIX.4.4", senderCompId, targetCompId);
        var defaults = new SettingsDictionary();
        defaults.SetString(SessionSettings.CONNECTION_TYPE, "acceptor");
        defaults.SetString(SessionSettings.SOCKET_ACCEPT_HOST, "127.0.0.1");
        defaults.SetLong(SessionSettings.SOCKET_ACCEPT_PORT, port);
        defaults.SetBool(SessionSettings.NON_STOP_SESSION, true);
        defaults.SetBool(SessionSettings.USE_DATA_DICTIONARY, false);
        defaults.SetString(SessionSettings.FILE_STORE_PATH, storePath);

        var settings = new SessionSettings();
        settings.Set(defaults);
        settings.Set(_sessionId, new SettingsDictionary());

        _acceptor = new ThreadedSocketAcceptor(
            this, new FileStoreFactory(settings), settings, NullLoggerFactory.Instance, null);
    }

    public bool IsLoggedOn => _isLoggedOn;

    public int HeartbeatsReceived => Volatile.Read(ref _heartbeatsReceived);

    public ConcurrentQueue<Message> LogonsReceived { get; } = new();

    public int LogoutsReceived => Volatile.Read(ref _logoutsReceived);

    /// <summary>Application messages received other than orders.</summary>
    public int OtherMessagesReceived => Volatile.Read(ref _otherMessagesReceived);

    public ConcurrentQueue<NewOrderSingle> OrdersReceived { get; } = new();

    /// <summary>Called for each order received; by default, orders are not answered.</summary>
    public Action<NewOrderSingle> OnOrder { get; set; } = _ => { };

    public bool Send(Message message) => Session.SendToTarget(message, _sessionId);

    public void Start() => _acceptor.Start();

    public void Stop() => _acceptor.Stop();

    public void Dispose() => _acceptor.Dispose();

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

    public void FromApp(Message message, SessionID sessionID)
    {
        if (message is NewOrderSingle order)
        {
            OrdersReceived.Enqueue(order);
            OnOrder(order);
        }
        else
        {
            Interlocked.Increment(ref _otherMessagesReceived);
        }
    }
}
