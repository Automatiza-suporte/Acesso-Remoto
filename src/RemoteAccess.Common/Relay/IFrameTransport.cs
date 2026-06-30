namespace RemoteAccess.Common.Relay;

/// <summary>
/// Transporte de frames binários opacos. Cada frame é uma unidade atômica
/// (uma mensagem WebSocket binária). <see cref="ReceiveAsync"/> devolve null
/// quando o outro lado fecha a conexão de forma limpa.
/// </summary>
public interface IFrameTransport
{
    Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default);
    Task<byte[]?> ReceiveAsync(CancellationToken ct = default);
}
