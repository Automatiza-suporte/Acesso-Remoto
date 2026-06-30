using RemoteAccess.Common.Relay;
using RemoteAccess.Relay.Tests;

namespace RemoteAccess.Relay.Tests;

public class ScaffoldTests
{
    [Fact]
    public async Task InMemoryTransport_Pair_Works()
    {
        var (a, b) = InMemoryFrameTransport.CreatePair();
        await a.SendAsync(new byte[] { 1 });
        Assert.Equal(new byte[] { 1 }, await b.ReceiveAsync(CancellationToken.None));
    }
}
