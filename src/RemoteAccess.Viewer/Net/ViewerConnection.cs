using System.IO;
using System.Net.Sockets;
using System.Runtime.Versioning;
using RemoteAccess.Common;
using RemoteAccess.Common.ClipboardSync;
using RemoteAccess.Common.Files;
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;
using RemoteAccess.Viewer.Rendering;

namespace RemoteAccess.Viewer.Net;

/// <summary>Client connection to a Host: handshake, receive loop, and send helpers.</summary>
[SupportedOSPlatform("windows")]
public sealed class ViewerConnection : IDisposable
{
    private readonly string _host;
    private readonly int _port;
    private readonly string _password;
    private readonly string _downloadDir;

    private TcpClient? _client;
    private NetworkStream? _stream;
    private MessageChannel? _channel;
    private ClipboardSyncService? _clipboard;
    private FileReceiver? _receiver;

    public ViewerConnection(string host, int port, string password, string downloadDir)
    {
        _host = host;
        _port = port;
        _password = password;
        _downloadDir = downloadDir;
    }

    public FrameBuffer? Frame { get; private set; }

    /// <summary>Raised (off the UI thread) after one or more tiles have been applied.</summary>
    public event Action? FrameUpdated;
    public event Action<string>? StatusChanged;
    public event Action? Disconnected;

    /// <summary>Connects and authenticates. Returns false on wrong password or connection failure.</summary>
    public async Task<bool> ConnectAsync(CancellationToken ct)
    {
        _client = new TcpClient();
        await _client.ConnectAsync(_host, _port, ct);
        _stream = _client.GetStream();
        _channel = new MessageChannel(_stream);

        StatusChanged?.Invoke("Autenticando...");
        if (!await AuthHandshake.AuthenticateClientAsync(_channel, _password, ct))
        {
            StatusChanged?.Invoke("Senha incorreta.");
            return false;
        }

        var info = await _channel.ReceiveAsync(ct);
        if (info is not ScreenInfoMessage screen)
        {
            StatusChanged?.Invoke("Resposta inesperada do host.");
            return false;
        }

        Frame = new FrameBuffer(screen.Width, screen.Height);
        _clipboard = new ClipboardSyncService(new ClipboardSync.WpfClipboardAccess());
        _receiver = new FileReceiver(_downloadDir);
        StatusChanged?.Invoke("Conectado.");
        return true;
    }

    public async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var watchdog = new HeartbeatWatchdog();
        watchdog.Touch(DateTime.UtcNow);
        var checkInterval = TimeSpan.FromSeconds(4);
        var staleTimeout = TimeSpan.FromSeconds(10);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                IMessage? msg;
                using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    readCts.CancelAfter(checkInterval);
                    try
                    {
                        msg = await _channel!.ReceiveAsync(readCts.Token);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        if (watchdog.IsStale(DateTime.UtcNow, staleTimeout))
                        {
                            StatusChanged?.Invoke("Conexão perdida (host sem resposta).");
                            break;
                        }
                        continue; // no message this interval, but host still within tolerance
                    }
                }

                if (msg is null) break;
                watchdog.Touch(DateTime.UtcNow);

                switch (msg)
                {
                    case FrameTileMessage tile:
                        Frame!.ApplyTile(tile.Region, tile.JpegBytes, JpegDecoder.Decode);
                        FrameUpdated?.Invoke();
                        break;
                    case ClipboardUpdateMessage clip:
                        _clipboard!.ApplyRemote(clip);
                        break;
                    case FileOfferMessage or FileChunkMessage or FileEndMessage:
                        _receiver!.Accept(msg);
                        break;
                    case DisconnectMessage:
                        return;
                    case HeartbeatMessage:
                        break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (Exception)
        {
            StatusChanged?.Invoke("Erro de protocolo. Sessão encerrada.");
        }
        finally { Disconnected?.Invoke(); }
    }

    public Task SendMouseAsync(MouseInputMessage msg) => _channel!.SendAsync(msg);
    public Task SendKeyAsync(KeyInputMessage msg) => _channel!.SendAsync(msg);

    /// <summary>
    /// Sends a heartbeat every 3s so the Host's read-timeout watchdog does not tear down an
    /// idle-but-alive session. Run alongside <see cref="ReceiveLoopAsync"/>.
    /// </summary>
    public async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
                await _channel!.SendAsync(new HeartbeatMessage(), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
    }

    /// <summary>Reports a local clipboard change to the host (suppressing echo via the service).</summary>
    public async Task OnLocalClipboardChangedAsync()
    {
        var msg = _clipboard!.OnLocalClipboardChanged();
        if (msg is not null)
            await _channel!.SendAsync(msg);
    }

    /// <summary>Sends a local file to the host.</summary>
    public async Task SendFileAsync(string path)
    {
        foreach (var msg in new FileSender().BuildMessages(path))
            await _channel!.SendAsync(msg);
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _client?.Dispose();
    }
}
