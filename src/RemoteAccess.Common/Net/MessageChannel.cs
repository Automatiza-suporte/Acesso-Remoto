namespace RemoteAccess.Common.Net;

/// <summary>Typed send/receive of protocol messages over a stream. Sends are serialized with a lock.</summary>
public sealed class MessageChannel : IMessageChannel
{
    private readonly Stream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public MessageChannel(Stream stream) => _stream = stream;

    public async Task SendAsync(IMessage message, CancellationToken ct = default)
    {
        byte[] frame = Protocol.Encode(message.Type, message.Serialize());
        await _sendLock.WaitAsync(ct);
        try
        {
            await _stream.WriteAsync(frame, ct);
            await _stream.FlushAsync(ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    /// <summary>Reads one message, or null on a clean end-of-stream.</summary>
    public async Task<IMessage?> ReceiveAsync(CancellationToken ct = default)
    {
        var frame = await Protocol.ReadAsync(_stream, ct);
        if (frame is null)
            return null;
        return MessageCodec.Decode(frame.Value.Type, frame.Value.Payload);
    }
}
