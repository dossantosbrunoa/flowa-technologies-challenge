using OrderGenerator.Infrastructure.Fix.Sessions;
using OrderGenerator.Infrastructure.Options;
using QuickFix;

namespace OrderGenerator.Tests.Infrastructure.Fix.Sessions;

public class FixSessionSettingsFactoryTests
{
    private static readonly FixSessionOptions Options = new()
    {
        Host = "orderaccumulator",
        Port = 9878,
        SenderCompId = "ORDER_GENERATOR",
        TargetCompId = "ORDER_ACCUMULATOR",
        HeartbeatIntervalSeconds = 15,
        ReconnectIntervalSeconds = 5,
        FileStorePath = "some-directory",
    };

    [Fact]
    public void GivenOptions_WhenCreatingSettings_ThenSingleFix44InitiatorSessionIsConfigured()
    {
        var settings = FixSessionSettingsFactory.Create(Options);

        var sessionId = Assert.Single(settings.GetSessions());
        Assert.Equal(new SessionID("FIX.4.4", "ORDER_GENERATOR", "ORDER_ACCUMULATOR"), sessionId);

        var session = settings.Get(sessionId);
        Assert.Equal("initiator", session.GetString(SessionSettings.CONNECTION_TYPE));
        Assert.Equal("orderaccumulator", session.GetString(SessionSettings.SOCKET_CONNECT_HOST));
        Assert.Equal(9878, session.GetInt(SessionSettings.SOCKET_CONNECT_PORT));
        Assert.Equal(15, session.GetInt(SessionSettings.HEARTBTINT));
        Assert.True(session.GetBool(SessionSettings.NON_STOP_SESSION));
    }

    [Fact]
    public void GivenOptions_WhenCreatingSettings_ThenReconnectIntervalIsInTheDefaultSection()
    {
        // SocketInitiator reads ReconnectInterval from the default section only.
        var settings = FixSessionSettingsFactory.Create(Options);

        Assert.Equal(5, settings.Get().GetInt(SessionSettings.RECONNECT_INTERVAL));
    }

    [Fact]
    public void GivenOptions_WhenCreatingSettings_ThenSequenceNumbersAndMessagesArePersisted()
    {
        var session = FixSessionSettingsFactory.Create(Options).Get(
            new SessionID("FIX.4.4", "ORDER_GENERATOR", "ORDER_ACCUMULATOR"));

        Assert.Equal("some-directory", session.GetString(SessionSettings.FILE_STORE_PATH));
        Assert.True(session.GetBool(SessionSettings.PERSIST_MESSAGES));
        Assert.False(session.GetBool(SessionSettings.RESET_ON_LOGON));
        Assert.False(session.GetBool(SessionSettings.RESET_ON_LOGOUT));
        Assert.False(session.GetBool(SessionSettings.RESET_ON_DISCONNECT));
    }

    [Fact]
    public void GivenOptions_WhenCreatingSettings_ThenFix44DataDictionaryFromOutputIsUsed()
    {
        var session = FixSessionSettingsFactory.Create(Options).Get(
            new SessionID("FIX.4.4", "ORDER_GENERATOR", "ORDER_ACCUMULATOR"));

        Assert.True(session.GetBool(SessionSettings.USE_DATA_DICTIONARY));
        var path = session.GetString(SessionSettings.DATA_DICTIONARY);
        Assert.Equal(FixSessionSettingsFactory.DataDictionaryPath, path);
        Assert.True(File.Exists(path), $"Data dictionary not found at {path}.");
    }
}
