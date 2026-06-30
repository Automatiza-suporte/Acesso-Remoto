namespace RemoteAccess.Common.Net;

/// <summary>Canal capaz de enviar e receber mensagens do protocolo.</summary>
public interface IMessageChannel
{
    Task SendAsync(IMessage message, CancellationToken ct = default);
    Task<IMessage?> ReceiveAsync(CancellationToken ct = default);
}
