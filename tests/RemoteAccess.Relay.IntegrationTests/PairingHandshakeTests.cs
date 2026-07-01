using Microsoft.AspNetCore.Mvc.Testing;
using RemoteAccess.Common.Crypto;

namespace RemoteAccess.Relay.IntegrationTests;

public class PairingHandshakeTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public PairingHandshakeTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Register_Assigns_Six_Digit_Code()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var (host, viewer, code) = await RelayWs.ConnectAndPairAsync(_factory, cts.Token);
        using (host) using (viewer)
        {
            Assert.Equal(6, code.Length);
            Assert.All(code, c => Assert.True(char.IsDigit(c)));
        }
    }

    [Fact]
    public async Task Both_Sides_Derive_Same_Sas_And_Mirrored_Keys_Through_Relay()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var (host, viewer, code) = await RelayWs.ConnectAndPairAsync(_factory, cts.Token);
        using (host) using (viewer)
        {
            var hHost = SessionHandshake.PerformAsync(host, isHost: true, code, cts.Token);
            var hViewer = SessionHandshake.PerformAsync(viewer, isHost: false, code, cts.Token);
            var rh = await hHost;
            var rv = await hViewer;

            Assert.Equal(rh.Sas, rv.Sas);
            Assert.Equal(rh.SendKey, rv.RecvKey);
            Assert.Equal(rh.RecvKey, rv.SendKey);
        }
    }
}
