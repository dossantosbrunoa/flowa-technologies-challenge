using Microsoft.Extensions.Options;
using OrderGenerator.Infrastructure.Options;
using QuickFix.Store;
using QuickFix.Transport;

namespace OrderGenerator.Infrastructure.Fix.Sessions;

/// <summary>
/// Runs the QuickFIX/n initiator with the host. Starting does not wait for the counterparty:
/// QuickFIX/n keeps trying to connect every ReconnectInterval and logs on when it becomes available.
/// Stopping sends a Logout before disconnecting.
/// </summary>
public sealed class FixInitiatorHostedService(
    IOptions<FixSessionOptions> options,
    FixInitiatorApplication application,
    ILoggerFactory loggerFactory,
    ILogger<FixInitiatorHostedService> logger) : IHostedService, IDisposable
{
    private SocketInitiator? _initiator;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = FixSessionSettingsFactory.Create(options.Value);
        // QuickFIX/n writes its own logs (including raw FIX messages) through this logger factory,
        // under the "QuickFix" category, filtered by configuration.
        _initiator = new SocketInitiator(application, new FileStoreFactory(settings), settings, loggerFactory, null);
        _initiator.Start();
        logger.LogInformation(
            "FIX initiator started; connecting to {Host}:{Port}", options.Value.Host, options.Value.Port);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_initiator != null && !_initiator.IsStopped)
        {
            _initiator.Stop();
            logger.LogInformation("FIX initiator stopped");
        }

        return Task.CompletedTask;
    }

    public void Dispose() => _initiator?.Dispose();
}
