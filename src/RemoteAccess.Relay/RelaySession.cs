using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay;

/// <summary>Pump cego: copia frames opacos entre dois transportes nos dois sentidos.</summary>
public static class RelaySession
{
    public static async Task PumpAsync(IFrameTransport a, IFrameTransport b, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var aToB = CopyAsync(a, b, cts);
        var bToA = CopyAsync(b, a, cts);
        await Task.WhenAll(aToB, bToA);
    }

    private static async Task CopyAsync(IFrameTransport from, IFrameTransport to, CancellationTokenSource cts)
    {
        try
        {
            while (true)
            {
                byte[]? frame;
                try { frame = await from.ReceiveAsync(cts.Token); }
                catch (OperationCanceledException) { break; }
                catch { break; }

                if (frame is null) break;

                try { await to.SendAsync(frame, cts.Token); }
                catch (OperationCanceledException) { break; }
                catch { break; }
            }
        }
        finally
        {
            cts.Cancel();
        }
    }
}
