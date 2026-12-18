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

    public static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// QuickFIX/n keeps a process-wide session registry, so tests running in parallel need
    /// distinct CompIDs.
    /// </summary>
    public static string UniqueCompId(string prefix) => $"{prefix}_{Guid.NewGuid():N}";
}
