using System.Net.WebSockets;

namespace RemoteAccess.Common.Relay;

/// <summary>
/// <see cref="IFrameTransport"/> sobre um <see cref="WebSocket"/>. Cada frame é
/// enviado como uma mensagem binária completa; a recepção remonta uma mensagem
/// binária inteira. Devolve null quando o par fecha a conexão.
/// </summary>
public sealed class WebSocketFrameTransport : IFrameTransport, IDisposable
{
    private const int MaxFrameSize = 16 * 1024 * 1024; // 16 MB por frame
    private readonly WebSocket _socket;
    private readonly byte[] _receiveBuffer = new byte[64 * 1024];

    public WebSocketFrameTransport(WebSocket socket) => _socket = socket;

    public Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default) =>
        _socket.SendAsync(frame, WebSocketMessageType.Binary, endOfMessage: true, ct).AsTask();

    public async Task<byte[]?> ReceiveAsync(CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        while (true)
        {
            WebSocketReceiveResult result;
            try
            {
                result = await _socket.ReceiveAsync(_receiveBuffer, ct);
            }
            catch (WebSocketException)
            {
                return null;
            }

            if (result.MessageType == WebSocketMessageType.Close)
                return null;

            ms.Write(_receiveBuffer, 0, result.Count);
            if (ms.Length > MaxFrameSize)
                throw new InvalidOperationException("Frame WebSocket excede o tamanho máximo.");

            if (result.EndOfMessage)
                return ms.ToArray();
        }
    }

    public void Dispose() => _socket.Dispose();
}
