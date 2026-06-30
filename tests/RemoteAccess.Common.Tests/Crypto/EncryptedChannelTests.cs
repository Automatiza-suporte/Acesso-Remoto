using System.Linq;
using System.Security.Cryptography;
using RemoteAccess.Common;
using RemoteAccess.Common.Crypto;
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Tests.Relay;

namespace RemoteAccess.Common.Tests.Crypto;

public class EncryptedChannelTests
{
    private static (EncryptedChannel Host, EncryptedChannel Viewer) Pair()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var k1 = RandomNumberGenerator.GetBytes(32); // host envia / viewer recebe
        var k2 = RandomNumberGenerator.GetBytes(32); // viewer envia / host recebe
        var host = new EncryptedChannel(hostT, sendKey: k1, recvKey: k2);
        var viewer = new EncryptedChannel(viewerT, sendKey: k2, recvKey: k1);
        return (host, viewer);
    }

    [Fact]
    public async Task Message_RoundTrips_Encrypted()
    {
        var (host, viewer) = Pair();
        await host.SendAsync(new ScreenInfoMessage(1920, 1080));
        var msg = await viewer.ReceiveAsync();
        var screen = Assert.IsType<ScreenInfoMessage>(msg);
        Assert.Equal(1920, screen.Width);
        Assert.Equal(1080, screen.Height);
    }

    [Fact]
    public async Task Different_Message_Types_RoundTrip()
    {
        var (host, viewer) = Pair();
        await host.SendAsync(new MouseInputMessage(100, 200, MouseButtons.Left, 0));
        var mouse = Assert.IsType<MouseInputMessage>(await viewer.ReceiveAsync());
        Assert.Equal(100, mouse.X);
        Assert.Equal(MouseButtons.Left, mouse.Buttons);
    }

    [Fact]
    public async Task Wire_Bytes_Are_Not_Plaintext()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var key = RandomNumberGenerator.GetBytes(32);
        var host = new EncryptedChannel(hostT, key, RandomNumberGenerator.GetBytes(32));
        await host.SendAsync(new ClipboardUpdateMessage("segredo-no-clipboard"));

        var wire = await viewerT.ReceiveAsync(); // bytes crus que o relay veria
        Assert.NotNull(wire);
        var asText = System.Text.Encoding.UTF8.GetString(wire!);
        Assert.DoesNotContain("segredo-no-clipboard", asText);
    }

    [Fact]
    public async Task Receive_Returns_Null_When_Transport_Closes()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var k = RandomNumberGenerator.GetBytes(32);
        var viewer = new EncryptedChannel(viewerT, k, k);
        hostT.Close();
        Assert.Null(await viewer.ReceiveAsync());
    }

    [Fact]
    public async Task Concurrent_Sends_All_Arrive_Intact()
    {
        var (host, viewer) = Pair();
        const int n = 200;

        var sends = Enumerable.Range(0, n)
            .Select(i => Task.Run(() => host.SendAsync(new MouseInputMessage(i, i, MouseButtons.None, 0))))
            .ToArray();
        await Task.WhenAll(sends);

        var seen = new HashSet<int>();
        for (int i = 0; i < n; i++)
        {
            var msg = Assert.IsType<MouseInputMessage>(await viewer.ReceiveAsync());
            seen.Add(msg.X);
        }
        Assert.Equal(n, seen.Count);
    }
}
