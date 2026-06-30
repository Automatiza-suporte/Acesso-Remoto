using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay;

/// <summary>Orquestra uma conexão: lê o controle, registra/pareia e bombeia.</summary>
public static class RelayConnection
{
    public static async Task HandleAsync(
        IFrameTransport transport, PairingRegistry registry, RelayMetrics metrics, CancellationToken ct)
    {
        var first = await transport.ReceiveAsync(ct);
        if (first is null) return;

        PairingOp op;
        string text;
        try { (op, text) = PairingProtocol.Decode(first); }
        catch (FormatException) { return; }

        switch (op)
        {
            case PairingOp.Register:
                await HandleHostAsync(transport, registry, ct);
                break;
            case PairingOp.Join:
                await HandleViewerAsync(transport, registry, metrics, text, ct);
                break;
            default:
                await transport.SendAsync(PairingProtocol.EncodeError("UnexpectedOp"), ct);
                break;
        }
    }

    private static async Task HandleHostAsync(IFrameTransport host, PairingRegistry registry, CancellationToken ct)
    {
        var pending = registry.Register(host);
        await host.SendAsync(PairingProtocol.EncodeRegistered(pending.Code), ct);

        try
        {
            using var ttlCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            ttlCts.CancelAfter(registry.Ttl);
            await pending.ViewerArrived.Task.WaitAsync(ttlCts.Token);
        }
        catch (OperationCanceledException)
        {
            // TTL ou desconexão do host. Se o host vencer o CAS, nenhum viewer
            // assumiu a sessão → limpa e sai. Se perder, um viewer assumiu
            // concorrentemente → segue para aguardar o fim da sessão (não descarta
            // o socket do host sob o pump do viewer).
            if (pending.TryBeginSession())
            {
                registry.Remove(pending.Code);
                return;
            }
        }

        await pending.SessionEnded.Task;
    }

    private static async Task HandleViewerAsync(
        IFrameTransport viewer, PairingRegistry registry, RelayMetrics metrics, string code, CancellationToken ct)
    {
        if (!registry.TryClaim(code, out var pending) || pending is null)
        {
            await viewer.SendAsync(PairingProtocol.EncodeError("NoSuchSession"), ct);
            return;
        }

        // Arbitra contra o timeout do host: se o host já desistiu (venceu o CAS),
        // não há sessão para estabelecer.
        if (!pending.TryBeginSession())
        {
            await viewer.SendAsync(PairingProtocol.EncodeError("SessionExpired"), ct);
            return;
        }

        pending.ViewerArrived.TrySetResult();
        metrics.IncrementSessions();
        try
        {
            await viewer.SendAsync(PairingProtocol.EncodePaired(), ct);
            await pending.Host.SendAsync(PairingProtocol.EncodePaired(), ct);
            await RelaySession.PumpAsync(pending.Host, viewer, ct);
        }
        finally
        {
            metrics.DecrementSessions();
            pending.SessionEnded.TrySetResult();
        }
    }
}
