using RemoteAccess.Common.Tests.Relay;

namespace RemoteAccess.Common.Tests.Relay;

public class InMemoryFrameTransportTests
{
    [Fact]
    public async Task Frame_Sent_On_A_Arrives_On_B()
    {
        var (a, b) = InMemoryFrameTransport.CreatePair();
        await a.SendAsync(new byte[] { 1, 2, 3 });
        var received = await b.ReceiveAsync(CancellationToken.None);
        Assert.Equal(new byte[] { 1, 2, 3 }, received);
    }

    [Fact]
    public async Task Close_Makes_Receive_Return_Null()
    {
        var (a, b) = InMemoryFrameTransport.CreatePair();
        a.Close();
        var received = await b.ReceiveAsync(CancellationToken.None);
        Assert.Null(received);
    }
}
