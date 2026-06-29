using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using RemoteAccess.Common;
using RemoteAccess.Common.ClipboardSync;
using RemoteAccess.Common.Files;
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;
using RemoteAccess.Host.Capture;
using RemoteAccess.Host.ClipboardSync; // WpfClipboardAccess
using RemoteAccess.Host.Input;

namespace RemoteAccess.Host.Net;

/// <summary>Accepts one authenticated session and runs the send/receive loops.</summary>
[SupportedOSPlatform("windows")]
public sealed class HostConnection
{
    private readonly int _port;
    private readonly string _password;
    private readonly int _tileSize;
    private readonly int _quality;
    private readonly int _targetFps;
    private readonly string _downloadDir;
    private readonly TimeSpan _readTimeout;
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(3);

    public HostConnection(int port, string password, string downloadDir,
        int tileSize = 256, int quality = 75, int targetFps = 15, TimeSpan? readTimeout = null)
    {
        _port = port;
        _password = password;
        _downloadDir = downloadDir;
        _tileSize = tileSize;
        _quality = quality;
        _targetFps = targetFps;
        _readTimeout = readTimeout ?? TimeSpan.FromSeconds(10);
    }

    public event Action<string>? StatusChanged;

    /// <summary>Listens, accepts one client, authenticates, and runs the session until disconnect or cancellation.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, _port);
        listener.Start();
        StatusChanged?.Invoke("Aguardando conexão...");
        try
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(ct);
            listener.Stop();
            using NetworkStream stream = client.GetStream();
            var channel = new MessageChannel(stream);

            if (!await AuthHandshake.AuthenticateAsync(channel, _password, ct))
            {
                StatusChanged?.Invoke("Senha incorreta. Conexão recusada.");
                return;
            }

            using var capturer = new GdiScreenCapturer();
            var (w, h) = capturer.ScreenSize;
            await channel.SendAsync(new ScreenInfoMessage(w, h), ct);
            StatusChanged?.Invoke("Conectado.");

            var injector = new InputInjector(w, h);
            var clipboard = new ClipboardSyncService(new WpfClipboardAccess());
            var receiver = new FileReceiver(_downloadDir);

            using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Task sendLoop = SendLoopAsync(channel, capturer, sessionCts.Token);
            Task recvLoop = ReceiveLoopAsync(channel, injector, clipboard, receiver, sessionCts);

            await Task.WhenAny(sendLoop, recvLoop);
            sessionCts.Cancel();
            await Task.WhenAll(
                sendLoop.ContinueWith(_ => { }, TaskScheduler.Default),
                recvLoop.ContinueWith(_ => { }, TaskScheduler.Default));

            StatusChanged?.Invoke("Sessão encerrada.");
        }
        catch (OperationCanceledException) { }
        catch (IOException)
        {
            StatusChanged?.Invoke("Conexão encerrada.");
        }
        finally
        {
            listener.Stop();
        }
    }

    private async Task SendLoopAsync(MessageChannel channel, IScreenCapturer capturer, CancellationToken ct)
    {
        var streamer = new FrameStreamer(capturer, _tileSize, _quality);
        var frameDelay = TimeSpan.FromMilliseconds(1000.0 / _targetFps);
        var lastHeartbeat = DateTime.UtcNow;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var tileMsg in streamer.NextFrame())
                    await channel.SendAsync(tileMsg, ct);

                if (DateTime.UtcNow - lastHeartbeat > HeartbeatInterval)
                {
                    await channel.SendAsync(new HeartbeatMessage(), ct);
                    lastHeartbeat = DateTime.UtcNow;
                }

                await Task.Delay(frameDelay, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { } // peer dropped
    }

    private async Task ReceiveLoopAsync(MessageChannel channel, InputInjector injector,
        ClipboardSyncService clipboard, FileReceiver receiver, CancellationTokenSource sessionCts)
    {
        var ct = sessionCts.Token;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                IMessage? msg;
                using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    readCts.CancelAfter(_readTimeout);
                    try
                    {
                        msg = await channel.ReceiveAsync(readCts.Token);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        StatusChanged?.Invoke("Conexão perdida (sem resposta).");
                        break; // read timed out: peer presumed gone
                    }
                }

                if (msg is null) break; // clean EOF

                switch (msg)
                {
                    case MouseInputMessage mouse: injector.Apply(mouse); break;
                    case KeyInputMessage key: injector.Apply(key); break;
                    case ClipboardUpdateMessage clip: clipboard.ApplyRemote(clip); break;
                    case FileOfferMessage or FileChunkMessage or FileEndMessage: receiver.Accept(msg); break;
                    case DisconnectMessage: sessionCts.Cancel(); return;
                    case HeartbeatMessage: break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (Exception)
        {
            StatusChanged?.Invoke("Erro de protocolo. Sessão encerrada.");
        }
        finally { sessionCts.Cancel(); }
    }
}
