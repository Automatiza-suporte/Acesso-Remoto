using RemoteAccess.Common.Relay;
using RemoteAccess.Relay;

namespace RemoteAccess.Relay.Tests;

public class RelayConnectionTests
{
    [Fact]
    public async Task Host_And_Viewer_Pair_And_Frames_Relay_Through()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(1), codeFactory: () => "424242");
        var metrics = new RelayMetrics();
        var (hostClient, hostRelay) = InMemoryFrameTransport.CreatePair();
        var (viewerClient, viewerRelay) = InMemoryFrameTransport.CreatePair();

        await hostClient.SendAsync(PairingProtocol.EncodeRegister());
        var hostHandler = RelayConnection.HandleAsync(hostRelay, registry, metrics, CancellationToken.None);

        var reg = PairingProtocol.Decode((await hostClient.ReceiveAsync())!);
        Assert.Equal(PairingOp.Registered, reg.Op);
        Assert.Equal("424242", reg.Text);

        await viewerClient.SendAsync(PairingProtocol.EncodeJoin("424242"));
        var viewerHandler = RelayConnection.HandleAsync(viewerRelay, registry, metrics, CancellationToken.None);

        Assert.Equal(PairingOp.Paired, PairingProtocol.Decode((await viewerClient.ReceiveAsync())!).Op);
        Assert.Equal(PairingOp.Paired, PairingProtocol.Decode((await hostClient.ReceiveAsync())!).Op);

        await hostClient.SendAsync(new byte[] { 7, 7, 7 });
        Assert.Equal(new byte[] { 7, 7, 7 }, await viewerClient.ReceiveAsync(CancellationToken.None));

        await viewerClient.SendAsync(new byte[] { 5 });
        Assert.Equal(new byte[] { 5 }, await hostClient.ReceiveAsync(CancellationToken.None));

        hostClient.Close();
        await Task.WhenAll(hostHandler, viewerHandler).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Join_Unknown_Code_Gets_Error()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(1));
        var metrics = new RelayMetrics();
        var (viewerClient, viewerRelay) = InMemoryFrameTransport.CreatePair();

        await viewerClient.SendAsync(PairingProtocol.EncodeJoin("000000"));
        var handler = RelayConnection.HandleAsync(viewerRelay, registry, metrics, CancellationToken.None);

        var resp = PairingProtocol.Decode((await viewerClient.ReceiveAsync())!);
        Assert.Equal(PairingOp.Error, resp.Op);
        await handler.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Host_Times_Out_And_Cleans_Up_When_No_Viewer_Joins()
    {
        var registry = new PairingRegistry(TimeSpan.FromMilliseconds(150), codeFactory: () => "555000");
        var metrics = new RelayMetrics();
        var (hostClient, hostRelay) = InMemoryFrameTransport.CreatePair();

        await hostClient.SendAsync(PairingProtocol.EncodeRegister());
        var handler = RelayConnection.HandleAsync(hostRelay, registry, metrics, CancellationToken.None);

        Assert.Equal(PairingOp.Registered, PairingProtocol.Decode((await hostClient.ReceiveAsync())!).Op);

        // Sem viewer: após o TTL, o handler retorna e a pendência é removida.
        await handler.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, registry.PendingCount);
    }
}
