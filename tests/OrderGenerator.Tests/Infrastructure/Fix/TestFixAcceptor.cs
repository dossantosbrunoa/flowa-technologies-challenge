using Microsoft.Extensions.Logging.Abstractions;
using QuickFix;
using QuickFix.Fields;
using QuickFix.Store;

namespace OrderGenerator.Tests.Infrastructure.Fix;

/// <summary>
/// Counterparty for the initiator tests: a plain QuickFIX/n acceptor that records what it receives.
/// </summary>
internal sealed class TestFixAcceptor : IApplication, IDisposable
{
    private readonly ThreadedSocketAcceptor _acceptor;
    private int _heartbeatsReceived;
    private int _logoutsReceived;
    private volatile bool _isLoggedOn;

    public TestFixAcceptor(int port, string senderCompId, string targetCompId)
    {
        var defaults = new SettingsDictionary();
        defaults.SetString(SessionSettings.CONNECTION_TYPE, "acceptor");
        defaults.SetString(SessionSettings.SOCKET_ACCEPT_HOST, "127.0.0.1");
        defaults.SetLong(SessionSettings.SOCKET_ACCEPT_PORT, port);
        defaults.SetBool(SessionSettings.NON_STOP_SESSION, true);
        defaults.SetBool(SessionSettings.USE_DATA_DICTIONARY, false);
        defaults.SetBool(SessionSettings.RESET_ON_LOGON, true);
        defaults.SetBool(SessionSettings.RESET_ON_LOGOUT, true);
        defaults.SetBool(SessionSettings.RESET_ON_DISCONNECT, true);

        var settings = new SessionSettings();
        settings.Set(defaults);
        settings.Set(new SessionID("FIX.4.4", senderCompId, targetCompId), new SettingsDictionary());

        _acceptor = new ThreadedSocketAcceptor(
            this, new MemoryStoreFactory(), settings, NullLoggerFactory.Instance, null);
    }

    public bool IsLoggedOn => _isLoggedOn;

    public int HeartbeatsReceived => Volatile.Read(ref _heartbeatsReceived);

    public int LogoutsReceived => Volatile.Read(ref _logoutsReceived);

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
    }
}
