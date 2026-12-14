using System.Net;
using System.Net.Sockets;

namespace GuidanceAssistant.IntegrationTests.Asking;

/// <summary>Breaks the first connection, as a server that restarts does, and never answers the ones after it.</summary>
internal sealed class DroppingServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, port: 0);
    private readonly List<TcpClient> _silent = [];
    private readonly Task _serving;

    public DroppingServer()
    {
        _listener.Start();
        _serving = ServeAsync();
    }

    public string Url => $"http://{_listener.LocalEndpoint}";

    public int Connections { get; private set; }

    public void Dispose()
    {
        _listener.Stop();
        _serving.Wait(TimeSpan.FromSeconds(5));
        _silent.ForEach(client => client.Dispose());
    }

    private async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                TcpClient client = await _listener.AcceptTcpClientAsync();
                if (++Connections == 1)
                    client.Dispose();
                else
                    _silent.Add(client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // The listener was stopped, which is how the test ends.
        }
    }
}
