using RemoteAccess.Common.Net;

namespace RemoteAccess.Common.Relay;

/// <summary>Resultado de um pareamento+handshake: canal cifrado pronto + SAS + código.</summary>
public sealed class RelaySessionResult : IDisposable
{
    private readonly IDisposable _transport;

    public IMessageChannel Channel { get; }
    public string Sas { get; }
    public string Code { get; }

    public RelaySessionResult(IMessageChannel channel, IDisposable transport, string sas, string code)
    {
        Channel = channel;
        _transport = transport;
        Sas = sas;
        Code = code;
    }

    public void Dispose()
    {
        (Channel as IDisposable)?.Dispose();
        _transport.Dispose();
    }
}
