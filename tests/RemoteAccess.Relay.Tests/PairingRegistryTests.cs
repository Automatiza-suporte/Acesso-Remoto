using RemoteAccess.Relay;

namespace RemoteAccess.Relay.Tests;

public class PairingRegistryTests
{
    private static (InMemoryFrameTransport, InMemoryFrameTransport) Pair() =>
        InMemoryFrameTransport.CreatePair();

    [Fact]
    public void Register_Returns_Pending_With_Code()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3), codeFactory: () => "482915");
        var (host, _) = Pair();
        var pending = registry.Register(host);
        Assert.Equal("482915", pending.Code);
        Assert.Same(host, pending.Host);
    }

    [Fact]
    public void Register_Avoids_Code_Collision()
    {
        int n = 0;
        var codes = new[] { "111111", "111111", "222222" };
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3), codeFactory: () => codes[n++]);
        var (h1, _) = Pair();
        var (h2, _) = Pair();
        var p1 = registry.Register(h1);
        var p2 = registry.Register(h2); // primeiro "111111" colide → usa "222222"
        Assert.Equal("111111", p1.Code);
        Assert.Equal("222222", p2.Code);
    }

    [Fact]
    public void TryClaim_Matches_And_Is_Single_Use()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3), codeFactory: () => "300000");
        var (host, _) = Pair();
        registry.Register(host);

        Assert.True(registry.TryClaim("300000", out var claimed));
        Assert.NotNull(claimed);
        Assert.False(registry.TryClaim("300000", out _)); // uso único
    }

    [Fact]
    public void TryClaim_Unknown_Code_Fails()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3));
        Assert.False(registry.TryClaim("999999", out var claimed));
        Assert.Null(claimed);
    }

    [Fact]
    public void TryClaim_Expired_Code_Fails()
    {
        var now = DateTimeOffset.UnixEpoch;
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3), codeFactory: () => "400000", now: () => now);
        var (host, _) = Pair();
        registry.Register(host);
        now = now.AddMinutes(4); // passou o TTL
        Assert.False(registry.TryClaim("400000", out _));
    }

    [Fact]
    public void Default_Code_Is_Six_Digits()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3));
        var (host, _) = Pair();
        var pending = registry.Register(host);
        Assert.Equal(6, pending.Code.Length);
        Assert.All(pending.Code, c => Assert.True(char.IsDigit(c)));
    }
}
