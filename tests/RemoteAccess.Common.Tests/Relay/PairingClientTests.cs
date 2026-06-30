using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Tests.Relay;

public class PairingClientTests
{
    [Fact]
    public async Task Register_Returns_Code_From_Relay()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        // Relay simulado: responde Register com Registered("777000").
        var relayTask = Task.Run(async () =>
        {
            var (op, _) = PairingProtocol.Decode((await relay.ReceiveAsync())!);
            Assert.Equal(PairingOp.Register, op);
            await relay.SendAsync(PairingProtocol.EncodeRegistered("777000"));
        });

        var code = await PairingClient.RegisterAsync(client, CancellationToken.None);

        Assert.Equal("777000", code);
        await relayTask;
    }

    [Fact]
    public async Task WaitPaired_Completes_On_Paired()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        await relay.SendAsync(PairingProtocol.EncodePaired());
        await PairingClient.WaitPairedAsync(client, CancellationToken.None); // não lança
    }

    [Fact]
    public async Task Join_Throws_On_Error()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        var relayTask = Task.Run(async () =>
        {
            await relay.ReceiveAsync(); // consome o Join
            await relay.SendAsync(PairingProtocol.EncodeError("NoSuchSession"));
        });

        var ex = await Assert.ThrowsAsync<PairingException>(
            () => PairingClient.JoinAsync(client, "000000", CancellationToken.None));
        Assert.Contains("NoSuchSession", ex.Message);
        await relayTask;
    }

    [Fact]
    public async Task Join_Completes_On_Paired()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        var relayTask = Task.Run(async () =>
        {
            var (op, text) = PairingProtocol.Decode((await relay.ReceiveAsync())!);
            Assert.Equal(PairingOp.Join, op);
            Assert.Equal("123456", text);
            await relay.SendAsync(PairingProtocol.EncodePaired());
        });

        await PairingClient.JoinAsync(client, "123456", CancellationToken.None); // não lança
        await relayTask;
    }

    [Fact]
    public async Task Receive_Null_During_Pairing_Throws()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        relay.Close();
        await Assert.ThrowsAsync<PairingException>(
            () => PairingClient.RegisterAsync(client, CancellationToken.None));
    }
}
