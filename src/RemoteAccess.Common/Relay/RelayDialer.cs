using System.Net.WebSockets;
using RemoteAccess.Common.Crypto;

namespace RemoteAccess.Common.Relay;

/// <summary>Disca o relay por WebSocket, pareia e faz o handshake E2E.</summary>
public static class RelayDialer
{
    public static async Task<RelaySessionResult> RegisterAndHandshakeAsync(
        Uri relayUri, Action<string> onCodeAssigned, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        WebSocketFrameTransport? transport = null;
        try
        {
            await ws.ConnectAsync(relayUri, ct);
            transport = new WebSocketFrameTransport(ws);

            string code = await PairingClient.RegisterAsync(transport, ct);
            onCodeAssigned(code);

            await PairingClient.WaitPairedAsync(transport, ct);
            var hs = await SessionHandshake.PerformAsync(transport, isHost: true, code, ct);

            var channel = new EncryptedChannel(transport, hs.SendKey, hs.RecvKey);
            return new RelaySessionResult(channel, transport, hs.Sas, code);
        }
        catch
        {
            // transport.Dispose() já fecha o WebSocket; só dispõe ws direto se o transporte não foi criado.
            if (transport is not null) transport.Dispose();
            else ws.Dispose();
            throw;
        }
    }

    public static async Task<RelaySessionResult> JoinAndHandshakeAsync(
        Uri relayUri, string code, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        WebSocketFrameTransport? transport = null;
        try
        {
            await ws.ConnectAsync(relayUri, ct);
            transport = new WebSocketFrameTransport(ws);

            await PairingClient.JoinAsync(transport, code, ct);
            var hs = await SessionHandshake.PerformAsync(transport, isHost: false, code, ct);

            var channel = new EncryptedChannel(transport, hs.SendKey, hs.RecvKey);
            return new RelaySessionResult(channel, transport, hs.Sas, code);
        }
        catch
        {
            // transport.Dispose() já fecha o WebSocket; só dispõe ws direto se o transporte não foi criado.
            if (transport is not null) transport.Dispose();
            else ws.Dispose();
            throw;
        }
    }
}
