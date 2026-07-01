using Microsoft.AspNetCore.Mvc.Testing;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay.IntegrationTests;

public class JoinErrorTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public JoinErrorTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Join_Unknown_Code_Throws_PairingException()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var viewer = await RelayWs.ConnectAsync(_factory, cts.Token);

        await Assert.ThrowsAsync<PairingException>(
            () => PairingClient.JoinAsync(viewer, "000000", cts.Token));
    }
}
