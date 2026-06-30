using System.Net;
using System.Net.Sockets;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Integration.Tests;

/// <summary>A connected pair of MessageChannels over a real localhost TCP socket.</summary>
public sealed class LoopbackHarness : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly TcpClient _serverClient;
    private readonly TcpClient _clientClient;
    private readonly CancellationTokenSource _timeoutCts = new(TimeSpan.FromSeconds(15));

    public MessageChannel Server { get; }
    public MessageChannel Client { get; }

    public CancellationToken Timeout => _timeoutCts.Token;

    private LoopbackHarness(TcpListener listener, TcpClient serverSide, TcpClient clientSide)
    {
        _listener = listener;
        _serverClient = serverSide;
        _clientClient = clientSide;
        Server = new MessageChannel(serverSide.GetStream());
        Client = new MessageChannel(clientSide.GetStream());
    }

    public static async Task<LoopbackHarness> CreateAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); // OS-assigned free port
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var client = new TcpClient();
        Task connect = client.ConnectAsync(IPAddress.Loopback, port);
        TcpClient server = await listener.AcceptTcpClientAsync();
        await connect;

        return new LoopbackHarness(listener, server, client);
    }

    public ValueTask DisposeAsync()
    {
        _serverClient.Dispose();
        _clientClient.Dispose();
        _listener.Stop();
        _timeoutCts.Dispose();
        return ValueTask.CompletedTask;
    }
}
