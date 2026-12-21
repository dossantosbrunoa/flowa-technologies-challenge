using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using OrderAccumulator.Infrastructure.Fix.Sessions;
using OrderAccumulator.Infrastructure.Options;
using QuickFix;
using QuickFix.Store;

namespace OrderAccumulator.Tests.Infrastructure.Fix;

internal static class FixTestSupport
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Polls the condition until it holds or the timeout expires; returns its last value.</summary>
    public static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultTimeout;
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < limit)
        {
            if (condition())
                return true;
            await Task.Delay(50);
        }

        return condition();
    }

    /// <summary>Whether the application's own session, identified by its options, is logged on.</summary>
    public static bool IsLoggedOn(FixSessionOptions options)
    {
        var session = Session.LookupSession(FixSessionSettingsFactory.CreateSessionId(options));
        return session != null && session.IsLoggedOn;
    }

    /// <summary>
    /// The sequence number of the next message the application will send, read from its store while
    /// the application is stopped.
    /// </summary>
    public static ulong ReadNextSenderSeqNum(FixSessionOptions options)
    {
        using var store = new FileStore(options.FileStorePath, FixSessionSettingsFactory.CreateSessionId(options));
        return store.NextSenderMsgSeqNum;
    }

    /// <summary>
    /// A loopback port that is free now, taken outside the ephemeral ranges (Windows 49152–65535,
    /// Linux 32768–60999). The OS and Docker take ports from those ranges for outgoing connections and
    /// published containers, so a port chosen there could be taken before the test listens on it.
    /// </summary>
    public static int GetFreePort()
    {
        for (var attempt = 1; ; attempt++)
        {
            var port = Random.Shared.Next(20_000, 32_768);
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                listener.Stop();
                return port;
            }
            catch (SocketException) when (attempt < 100)
            {
            }
        }
    }

    /// <summary>
    /// QuickFIX/n keeps a process-wide session registry, so tests running in parallel need
    /// distinct CompIDs.
    /// </summary>
    public static string UniqueCompId(string prefix) => $"{prefix}_{Guid.NewGuid():N}";
}
