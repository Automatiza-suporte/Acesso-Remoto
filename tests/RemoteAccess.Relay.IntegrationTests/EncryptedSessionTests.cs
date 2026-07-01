using Microsoft.AspNetCore.Mvc.Testing;
using RemoteAccess.Common.Crypto;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Relay.IntegrationTests;

public class EncryptedSessionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public EncryptedSessionTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Encrypted_Messages_Flow_Both_Directions_Through_Relay()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var (host, viewer, code) = await RelayWs.ConnectAndPairAsync(_factory, cts.Token);
        using (host) using (viewer)
        {
            var hHost = SessionHandshake.PerformAsync(host, isHost: true, code, cts.Token);
            var hViewer = SessionHandshake.PerformAsync(viewer, isHost: false, code, cts.Token);
            var rh = await hHost;
            var rv = await hViewer;

            using var hostChannel = new EncryptedChannel(host, rh.SendKey, rh.RecvKey);
            using var viewerChannel = new EncryptedChannel(viewer, rv.SendKey, rv.RecvKey);

            await hostChannel.SendAsync(new ScreenInfoMessage(1920, 1080), cts.Token);
            var got = Assert.IsType<ScreenInfoMessage>(await viewerChannel.ReceiveAsync(cts.Token));
            Assert.Equal(1920, got.Width);
            Assert.Equal(1080, got.Height);

            await viewerChannel.SendAsync(new MouseInputMessage(42, 99, MouseButtons.Left, 0), cts.Token);
            var mouse = Assert.IsType<MouseInputMessage>(await hostChannel.ReceiveAsync(cts.Token));
            Assert.Equal(42, mouse.X);
            Assert.Equal(99, mouse.Y);
            Assert.Equal(MouseButtons.Left, mouse.Buttons);
        }
    }

    [Fact]
    public async Task Clipboard_Secret_Survives_Round_Trip()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var (host, viewer, code) = await RelayWs.ConnectAndPairAsync(_factory, cts.Token);
        using (host) using (viewer)
        {
            var hHost = SessionHandshake.PerformAsync(host, isHost: true, code, cts.Token);
            var hViewer = SessionHandshake.PerformAsync(viewer, isHost: false, code, cts.Token);
            var rh = await hHost;
            var rv = await hViewer;

            using var hostChannel = new EncryptedChannel(host, rh.SendKey, rh.RecvKey);
            using var viewerChannel = new EncryptedChannel(viewer, rv.SendKey, rv.RecvKey);

            const string secret = "segredo-super-sensivel";
            await hostChannel.SendAsync(new ClipboardUpdateMessage(secret), cts.Token);
            var clip = Assert.IsType<ClipboardUpdateMessage>(await viewerChannel.ReceiveAsync(cts.Token));
            Assert.Equal(secret, clip.Text);
        }
    }
}
