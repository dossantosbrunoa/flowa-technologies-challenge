using QuickFix;

namespace OrderAccumulator.Infrastructure.Fix;

/// <summary>
/// Builds the QuickFIX/n acceptor settings from <see cref="FixSessionOptions"/>.
/// </summary>
public static class FixSessionSettingsFactory
{
    public const string BeginString = "FIX.4.4";

    /// <summary>FIX 4.4 data dictionary copied to the output folder from the QuickFIXn.FIX44 package.</summary>
    public static readonly string DataDictionaryPath =
        Path.Combine(AppContext.BaseDirectory, "DataDictionary", "FIX44.xml");

    public static SessionSettings Create(FixSessionOptions options)
    {
        // Every key goes into the default section, which QuickFIX/n merges into each session.
        var defaults = new SettingsDictionary();
        defaults.SetString(SessionSettings.CONNECTION_TYPE, "acceptor");
        defaults.SetString(SessionSettings.SOCKET_ACCEPT_HOST, options.AcceptHost);
        defaults.SetLong(SessionSettings.SOCKET_ACCEPT_PORT, options.Port);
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
