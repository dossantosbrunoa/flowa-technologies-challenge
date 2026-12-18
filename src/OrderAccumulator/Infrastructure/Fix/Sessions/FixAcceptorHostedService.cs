using Microsoft.Extensions.Options;
using OrderAccumulator.Infrastructure.Options;
using QuickFix;
using QuickFix.Store;

namespace OrderAccumulator.Infrastructure.Fix.Sessions;

/// <summary>
/// Runs the QuickFIX/n acceptor with the host. Stopping logs out the active session before
/// closing the listening socket.
/// </summary>
public sealed class FixAcceptorHostedService(
    IOptions<FixSessionOptions> options,
    FixAcceptorApplication application,
    ILoggerFactory loggerFactory,
    ILogger<FixAcceptorHostedService> logger) : IHostedService, IDisposable
{
    private ThreadedSocketAcceptor? _acceptor;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = FixSessionSettingsFactory.Create(options.Value);
        // QuickFIX/n writes its own logs (including raw FIX messages) through this logger factory,
        // under the "QuickFix" category, filtered by configuration.
        _acceptor = new ThreadedSocketAcceptor(application, new FileStoreFactory(settings), settings, loggerFactory, null);
        _acceptor.Start();
        logger.LogInformation(
            "FIX acceptor listening on {Host}:{Port}", options.Value.AcceptHost, options.Value.Port);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_acceptor != null && _acceptor.IsStarted)
        {
            _acceptor.Stop();
            logger.LogInformation("FIX acceptor stopped");
        }

        return Task.CompletedTask;
    }

    public void Dispose() => _acceptor?.Dispose();
}
