using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Common.Tests.Net;

public class MessageChannelTests
{
    [Fact]
    public async Task Send_Then_Receive_RoundTrips_A_Message()
    {
        using var stream = new MemoryStream();
        var channel = new MessageChannel(stream);

        await channel.SendAsync(new ScreenInfoMessage(1920, 1080));
        stream.Position = 0;

        var received = await channel.ReceiveAsync();
        var info = Assert.IsType<ScreenInfoMessage>(received);
        Assert.Equal(1920, info.Width);
        Assert.Equal(1080, info.Height);
    }

    [Fact]
    public async Task Receive_Returns_Null_On_Clean_Eof()
    {
        using var stream = new MemoryStream();
        var channel = new MessageChannel(stream);
        Assert.Null(await channel.ReceiveAsync());
    }

    [Fact]
    public async Task Multiple_Messages_RoundTrip_In_Order()
    {
        using var stream = new MemoryStream();
        var channel = new MessageChannel(stream);
        await channel.SendAsync(new HeartbeatMessage());
        await channel.SendAsync(new DisconnectMessage("bye"));
        stream.Position = 0;

        Assert.IsType<HeartbeatMessage>(await channel.ReceiveAsync());
        var disc = Assert.IsType<DisconnectMessage>(await channel.ReceiveAsync());
        Assert.Equal("bye", disc.Reason);
    }
}
