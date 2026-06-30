using System.IO;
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

/// <summary>Roda a sessão do Host sobre um canal já conectado e cifrado.</summary>
[SupportedOSPlatform("windows")]
public sealed class HostConnection
{
    private readonly string _downloadDir;
    private readonly int _tileSize;
    private readonly int _quality;
    private readonly int _targetFps;
    private readonly TimeSpan _readTimeout;
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(3);

    public HostConnection(string downloadDir,
        int tileSize = 256, int quality = 75, int targetFps = 15, TimeSpan? readTimeout = null)
    {
        _downloadDir = downloadDir;
        _tileSize = tileSize;
        _quality = quality;
        _targetFps = targetFps;
        _readTimeout = readTimeout ?? TimeSpan.FromSeconds(10);
    }

    public event Action<string>? StatusChanged;

    public async Task RunSessionAsync(IMessageChannel channel, CancellationToken ct)
    {
        try
        {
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
    }

    private async Task SendLoopAsync(IMessageChannel channel, IScreenCapturer capturer, CancellationToken ct)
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
        catch (IOException) { }
    }

    private async Task ReceiveLoopAsync(IMessageChannel channel, InputInjector injector,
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
                        break;
                    }
                }

                if (msg is null) break;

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
