using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Common.Tests.Net;

public class AuthHandshakeTests
{
    // A simple in-memory bidirectional pipe: writes to one side are read on the other.
    private static (MessageChannel server, MessageChannel client) Pair()
    {
        var c2s = new BlockingMemoryStream();
        var s2c = new BlockingMemoryStream();
        var server = new MessageChannel(new DuplexStream(read: c2s, write: s2c));
        var client = new MessageChannel(new DuplexStream(read: s2c, write: c2s));
        return (server, client);
    }

    [Fact]
    public async Task Correct_Password_Succeeds_And_Replies_Ok()
    {
        var (server, client) = Pair();
        await client.SendAsync(new AuthRequestMessage("123456"));

        bool ok = await AuthHandshake.AuthenticateAsync(server, expectedPassword: "123456");

        Assert.True(ok);
        var reply = await client.ReceiveAsync();
        Assert.True(Assert.IsType<AuthResultMessage>(reply).Ok);
    }

    [Fact]
    public async Task Wrong_Password_Fails_And_Replies_NotOk()
    {
        var (server, client) = Pair();
        await client.SendAsync(new AuthRequestMessage("000000"));

        bool ok = await AuthHandshake.AuthenticateAsync(server, expectedPassword: "123456");

        Assert.False(ok);
        var reply = await client.ReceiveAsync();
        Assert.False(Assert.IsType<AuthResultMessage>(reply).Ok);
    }

    [Fact]
    public async Task NonAuth_First_Message_Fails()
    {
        var (server, client) = Pair();
        await client.SendAsync(new HeartbeatMessage());

        bool ok = await AuthHandshake.AuthenticateAsync(server, expectedPassword: "123456");

        Assert.False(ok);
    }

    [Fact]
    public async Task Eof_Before_Auth_Returns_False_Without_Throwing()
    {
        using var empty = new MemoryStream();
        var channel = new MessageChannel(empty);
        bool ok = await AuthHandshake.AuthenticateAsync(channel, "123456");
        Assert.False(ok);
    }
}
