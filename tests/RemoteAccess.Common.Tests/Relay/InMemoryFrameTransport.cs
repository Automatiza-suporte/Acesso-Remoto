using System.Threading.Channels;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Tests.Relay;

/// <summary>Dois transportes ligados: o que A envia, B recebe e vice-versa.</summary>
internal sealed class InMemoryFrameTransport : IFrameTransport
{
    private readonly ChannelReader<byte[]> _inbound;
    private readonly ChannelWriter<byte[]> _outbound;

    private InMemoryFrameTransport(ChannelReader<byte[]> inbound, ChannelWriter<byte[]> outbound)
    {
        _inbound = inbound;
        _outbound = outbound;
    }

    public static (InMemoryFrameTransport A, InMemoryFrameTransport B) CreatePair()
    {
        var a2b = Channel.CreateUnbounded<byte[]>();
        var b2a = Channel.CreateUnbounded<byte[]>();
        var a = new InMemoryFrameTransport(b2a.Reader, a2b.Writer);
        var b = new InMemoryFrameTransport(a2b.Reader, b2a.Writer);
        return (a, b);
    }

    public Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default)
    {
        // Copia defensiva: o chamador pode reusar o buffer.
        _outbound.TryWrite(frame.ToArray());
        return Task.CompletedTask;
    }

    public async Task<byte[]?> ReceiveAsync(CancellationToken ct = default)
    {
        try
        {
            return await _inbound.ReadAsync(ct);
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    public void Close() => _outbound.TryComplete();
}
