using OrderGenerator.Infrastructure.Options;
using QuickFix;

namespace OrderGenerator.Infrastructure.Fix.Sessions;

/// <summary>
/// Builds the QuickFIX/n initiator settings from <see cref="FixSessionOptions"/>.
/// </summary>
public static class FixSessionSettingsFactory
{
    private const string BeginString = "FIX.4.4";

    /// <summary>FIX 4.4 data dictionary copied to the output folder from the QuickFIXn.FIX44 package.</summary>
    public static readonly string DataDictionaryPath =
        Path.Combine(AppContext.BaseDirectory, "DataDictionary", "FIX44.xml");

    public static SessionID CreateSessionId(FixSessionOptions options) =>
        new(BeginString, options.SenderCompId, options.TargetCompId);

    public static SessionSettings Create(FixSessionOptions options)
    {
        // Every key goes into the default section: QuickFIX/n merges it into each session, and the
        // SocketInitiator reads ReconnectInterval only from the defaults.
        var defaults = new SettingsDictionary();
        defaults.SetString(SessionSettings.CONNECTION_TYPE, "initiator");
        defaults.SetString(SessionSettings.SOCKET_CONNECT_HOST, options.Host);
        defaults.SetLong(SessionSettings.SOCKET_CONNECT_PORT, options.Port);
        defaults.SetLong(SessionSettings.HEARTBTINT, options.HeartbeatIntervalSeconds);
        defaults.SetLong(SessionSettings.RECONNECT_INTERVAL, options.ReconnectIntervalSeconds);
        defaults.SetBool(SessionSettings.NON_STOP_SESSION, true);
        defaults.SetBool(SessionSettings.USE_DATA_DICTIONARY, true);
        defaults.SetString(SessionSettings.DATA_DICTIONARY, DataDictionaryPath);
        // Sequence numbers and sent messages survive disconnections and restarts, so each side can ask
        // for what it missed. Both applications must agree: if only one resets, they refuse each other.
        // A redelivered order is not counted twice: the OrderAccumulator identifies it by its ClOrdID.
        defaults.SetString(SessionSettings.FILE_STORE_PATH, options.FileStorePath);
        defaults.SetBool(SessionSettings.PERSIST_MESSAGES, true);
        defaults.SetBool(SessionSettings.RESET_ON_LOGON, false);
        defaults.SetBool(SessionSettings.RESET_ON_LOGOUT, false);
        defaults.SetBool(SessionSettings.RESET_ON_DISCONNECT, false);

        var settings = new SessionSettings();
        settings.Set(defaults);
        settings.Set(
            CreateSessionId(options),
            new SettingsDictionary());
        return settings;
    }
}
