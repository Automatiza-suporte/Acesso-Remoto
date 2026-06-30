using RemoteAccess.Common.Net;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Crypto;

/// <summary>
/// Canal de mensagens cifrado (AES-256-GCM) sobre um <see cref="IFrameTransport"/>.
/// Plaintext por mensagem = [1 byte MessageType][payload]. O transporte (e portanto
/// o relay) só vê bytes selados.
/// </summary>
public sealed class EncryptedChannel : IMessageChannel, IDisposable
{
    private readonly IFrameTransport _transport;
    private readonly AeadCipher _sender;
    private readonly AeadCipher _receiver;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public EncryptedChannel(IFrameTransport transport, byte[] sendKey, byte[] recvKey)
    {
        _transport = transport;
        _sender = new AeadCipher(sendKey);
        _receiver = new AeadCipher(recvKey);
    }

    public async Task SendAsync(IMessage message, CancellationToken ct = default)
    {
        byte[] payload = message.Serialize();
        var plain = new byte[1 + payload.Length];
        plain[0] = (byte)message.Type;
        payload.CopyTo(plain, 1);

        await _sendLock.WaitAsync(ct);
        try
        {
            byte[] sealedFrame = _sender.Seal(plain);
            await _transport.SendAsync(sealedFrame, ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public async Task<IMessage?> ReceiveAsync(CancellationToken ct = default)
    {
        byte[]? sealedFrame = await _transport.ReceiveAsync(ct);
        if (sealedFrame is null) return null;
        byte[] plain = _receiver.Open(sealedFrame);
        var type = (MessageType)plain[0];
        var payload = plain[1..];
        return MessageCodec.Decode(type, payload);
    }

    public void Dispose()
    {
        _sender.Dispose();
        _receiver.Dispose();
        _sendLock.Dispose();
    }
}
