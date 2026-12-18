using OrderAccumulator.Infrastructure.Fix.Sessions;
using OrderAccumulator.Infrastructure.Options;
using QuickFix;

namespace OrderAccumulator.Tests.Infrastructure.Fix.Sessions;

public class FixSessionSettingsFactoryTests
{
    private static readonly FixSessionOptions Options = new()
    {
        AcceptHost = "0.0.0.0",
        Port = 9878,
        SenderCompId = "ORDER_ACCUMULATOR",
        TargetCompId = "ORDER_GENERATOR",
        FileStorePath = "some-directory",
    };

    private static readonly SessionID ExpectedSessionId = new("FIX.4.4", "ORDER_ACCUMULATOR", "ORDER_GENERATOR");

    [Fact]
    public void GivenOptions_WhenCreatingSettings_ThenSingleFix44AcceptorSessionIsConfigured()
    {
        var settings = FixSessionSettingsFactory.Create(Options);

        Assert.Equal(ExpectedSessionId, Assert.Single(settings.GetSessions()));
        var session = settings.Get(ExpectedSessionId);
        Assert.Equal("acceptor", session.GetString(SessionSettings.CONNECTION_TYPE));
        Assert.Equal("0.0.0.0", session.GetString(SessionSettings.SOCKET_ACCEPT_HOST));
        Assert.Equal(9878, session.GetInt(SessionSettings.SOCKET_ACCEPT_PORT));
        Assert.True(session.GetBool(SessionSettings.NON_STOP_SESSION));
    }

    [Fact]
    public void GivenOptions_WhenCreatingSettings_ThenSequenceNumbersAndMessagesArePersisted()
    {
        var session = FixSessionSettingsFactory.Create(Options).Get(ExpectedSessionId);

        Assert.Equal("some-directory", session.GetString(SessionSettings.FILE_STORE_PATH));
        Assert.True(session.GetBool(SessionSettings.PERSIST_MESSAGES));
        Assert.False(session.GetBool(SessionSettings.RESET_ON_LOGON));
        Assert.False(session.GetBool(SessionSettings.RESET_ON_LOGOUT));
        Assert.False(session.GetBool(SessionSettings.RESET_ON_DISCONNECT));
    }

    [Fact]
    public void GivenOptions_WhenCreatingSettings_ThenFix44DataDictionaryFromOutputIsUsed()
    {
        var session = FixSessionSettingsFactory.Create(Options).Get(ExpectedSessionId);

        Assert.True(session.GetBool(SessionSettings.USE_DATA_DICTIONARY));
        var path = session.GetString(SessionSettings.DATA_DICTIONARY);
        Assert.Equal(FixSessionSettingsFactory.DataDictionaryPath, path);
        Assert.True(File.Exists(path), $"Data dictionary not found at {path}.");
    }
}
