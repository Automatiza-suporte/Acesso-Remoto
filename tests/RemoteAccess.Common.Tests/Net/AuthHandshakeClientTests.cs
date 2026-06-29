using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Common.Tests.Net;

public class AuthHandshakeClientTests
{
    private static (MessageChannel a, MessageChannel b) Pair()
    {
        var x = new BlockingMemoryStream();
        var y = new BlockingMemoryStream();
        return (new MessageChannel(new DuplexStream(read: y, write: x)),
                new MessageChannel(new DuplexStream(read: x, write: y)));
    }

    [Fact]
    public async Task Client_Succeeds_When_Server_Accepts()
    {
        var (client, server) = Pair();
        // Server side runs concurrently and accepts the matching password.
        var serverTask = AuthHandshake.AuthenticateAsync(server, "123456");

        bool ok = await AuthHandshake.AuthenticateClientAsync(client, "123456");

        Assert.True(ok);
        Assert.True(await serverTask);
    }

    [Fact]
    public async Task Client_Fails_When_Server_Rejects()
    {
        var (client, server) = Pair();
        var serverTask = AuthHandshake.AuthenticateAsync(server, "999999");

        bool ok = await AuthHandshake.AuthenticateClientAsync(client, "123456");

        Assert.False(ok);
        Assert.False(await serverTask);
    }
}
