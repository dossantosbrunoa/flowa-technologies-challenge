using QuickFix;

namespace OrderGenerator.Infrastructure.Fix;

/// <summary>
/// Builds the QuickFIX/n initiator settings from <see cref="FixSessionOptions"/>.
/// </summary>
public static class FixSessionSettingsFactory
{
    public const string BeginString = "FIX.4.4";

    /// <summary>FIX 4.4 data dictionary copied to the output folder from the QuickFIXn.FIX44 package.</summary>
    public static readonly string DataDictionaryPath =
        Path.Combine(AppContext.BaseDirectory, "DataDictionary", "FIX44.xml");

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
        // Temporary (INC-003): sequence numbers live in memory, so both sides start over on every
        // logon. Reassess together with the MemoryStore before business messages are exchanged.
        defaults.SetBool(SessionSettings.RESET_ON_LOGON, true);
        defaults.SetBool(SessionSettings.RESET_ON_LOGOUT, true);
        defaults.SetBool(SessionSettings.RESET_ON_DISCONNECT, true);

        var settings = new SessionSettings();
        settings.Set(defaults);
        settings.Set(
            new SessionID(BeginString, options.SenderCompId, options.TargetCompId),
            new SettingsDictionary());
        return settings;
    }
}
