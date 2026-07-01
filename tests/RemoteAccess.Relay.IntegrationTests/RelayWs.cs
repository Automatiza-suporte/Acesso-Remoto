using Microsoft.AspNetCore.Mvc.Testing;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay.IntegrationTests;

/// <summary>Helpers para abrir WebSockets reais contra o relay hospedado em memória.</summary>
internal static class RelayWs
{
    public static async Task<WebSocketFrameTransport> ConnectAsync(
        WebApplicationFactory<Program> factory, CancellationToken ct)
    {
        var wsClient = factory.Server.CreateWebSocketClient();
        var uri = new Uri(factory.Server.BaseAddress, "ws");
        var socket = await wsClient.ConnectAsync(uri, ct);
        return new WebSocketFrameTransport(socket);
    }

    public static async Task<(WebSocketFrameTransport Host, WebSocketFrameTransport Viewer, string Code)>
        ConnectAndPairAsync(WebApplicationFactory<Program> factory, CancellationToken ct)
    {
        var host = await ConnectAsync(factory, ct);
        var viewer = await ConnectAsync(factory, ct);

        string code = await PairingClient.RegisterAsync(host, ct);
        var waitPaired = PairingClient.WaitPairedAsync(host, ct);
        await PairingClient.JoinAsync(viewer, code, ct);
        await waitPaired;

        return (host, viewer, code);
    }
}
