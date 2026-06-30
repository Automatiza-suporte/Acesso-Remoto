using RemoteAccess.Common.Crypto;
using RemoteAccess.Common.Tests.Relay;

namespace RemoteAccess.Common.Tests.Crypto;

public class SessionHandshakeTests
{
    [Fact]
    public async Task Both_Sides_Derive_Mirrored_Keys_And_Same_Sas()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();

        var hostTask = SessionHandshake.PerformAsync(hostT, isHost: true, "424242", CancellationToken.None);
        var viewerTask = SessionHandshake.PerformAsync(viewerT, isHost: false, "424242", CancellationToken.None);

        var host = await hostTask;
        var viewer = await viewerTask;

        Assert.Equal(host.Sas, viewer.Sas);
        Assert.Equal(host.SendKey, viewer.RecvKey);
        Assert.Equal(host.RecvKey, viewer.SendKey);
    }

    [Fact]
    public async Task Derived_Keys_Encrypt_End_To_End()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var hostTask = SessionHandshake.PerformAsync(hostT, true, "424242", CancellationToken.None);
        var viewerTask = SessionHandshake.PerformAsync(viewerT, false, "424242", CancellationToken.None);
        var host = await hostTask;
        var viewer = await viewerTask;

        var hostSender = new AeadCipher(host.SendKey);
        var viewerReceiver = new AeadCipher(viewer.RecvKey);
        var msg = new byte[] { 42, 43, 44 };
        Assert.Equal(msg, viewerReceiver.Open(hostSender.Seal(msg)));
    }
}
