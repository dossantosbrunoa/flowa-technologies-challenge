using System.Net;
using System.Net.Sockets;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Stands between the two applications and forwards bytes, so a test decides exactly when the
/// connection drops and when it may be established again.
/// </summary>
internal sealed class InterruptibleConnection : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly int _targetPort;
    private readonly List<TcpClient> _clients = [];
    private bool _isCut;

    public InterruptibleConnection(int targetPort)
    {
        _targetPort = targetPort;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptAsync();
    }

    public int Port { get; }

    /// <summary>Drops the connection: once this returns, nothing else reaches either side.</summary>
    public void Cut()
    {
        lock (_clients)
        {
            _isCut = true;
            CloseClients();
        }
    }

    public void Restore()
    {
        lock (_clients)
            _isCut = false;
    }

    public void Dispose()
    {
        Cut();
        _listener.Stop();
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
                _ = ForwardAsync(await _listener.AcceptTcpClientAsync());
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // The listener was stopped.
        }
    }

    private async Task ForwardAsync(TcpClient source)
    {
        var target = new TcpClient();
        try
        {
            lock (_clients)
                _clients.AddRange([source, target]);
            await target.ConnectAsync(IPAddress.Loopback, _targetPort);
            lock (_clients)
            {
                if (_isCut)
                    return;
            }

            await Task.WhenAny(
                source.GetStream().CopyToAsync(target.GetStream()),
                target.GetStream().CopyToAsync(source.GetStream()));
        }
        catch (Exception exception) when (exception is SocketException or IOException or ObjectDisposedException
            or InvalidOperationException)
        {
            // Either side is gone, or the connection was cut.
        }
        finally
        {
            source.Dispose();
            target.Dispose();
        }
    }

    private void CloseClients()
    {
        foreach (var client in _clients)
            client.Dispose();
        _clients.Clear();
    }
}
