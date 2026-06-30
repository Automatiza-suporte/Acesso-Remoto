using RemoteAccess.Relay;

namespace RemoteAccess.Relay.Tests;

public class RelaySessionTests
{
    [Fact]
    public async Task Pump_Forwards_Both_Directions()
    {
        var (clientA, relayA) = InMemoryFrameTransport.CreatePair();
        var (relayB, clientB) = InMemoryFrameTransport.CreatePair();
        var pump = RelaySession.PumpAsync(relayA, relayB);

        await clientA.SendAsync(new byte[] { 1, 2 });
        Assert.Equal(new byte[] { 1, 2 }, await clientB.ReceiveAsync(CancellationToken.None));

        await clientB.SendAsync(new byte[] { 9 });
        Assert.Equal(new byte[] { 9 }, await clientA.ReceiveAsync(CancellationToken.None));

        clientA.Close();
        await pump.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Pump_Ends_When_Either_Side_Closes()
    {
        var (clientA, relayA) = InMemoryFrameTransport.CreatePair();
        var (relayB, clientB) = InMemoryFrameTransport.CreatePair();
        var pump = RelaySession.PumpAsync(relayA, relayB);

        clientB.Close();
        await pump.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
