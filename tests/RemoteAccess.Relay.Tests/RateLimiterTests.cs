using RemoteAccess.Relay;

namespace RemoteAccess.Relay.Tests;

public class RateLimiterTests
{
    [Fact]
    public void Allows_Up_To_Max_Then_Blocks()
    {
        var now = DateTimeOffset.UnixEpoch;
        var limiter = new RateLimiter(maxPerWindow: 3, window: TimeSpan.FromMinutes(1), now: () => now);

        Assert.True(limiter.TryAcquire("1.2.3.4"));
        Assert.True(limiter.TryAcquire("1.2.3.4"));
        Assert.True(limiter.TryAcquire("1.2.3.4"));
        Assert.False(limiter.TryAcquire("1.2.3.4")); // 4ª excede
    }

    [Fact]
    public void Separate_Keys_Have_Separate_Budgets()
    {
        var now = DateTimeOffset.UnixEpoch;
        var limiter = new RateLimiter(1, TimeSpan.FromMinutes(1), () => now);
        Assert.True(limiter.TryAcquire("a"));
        Assert.True(limiter.TryAcquire("b"));
        Assert.False(limiter.TryAcquire("a"));
    }

    [Fact]
    public void Resets_After_Window()
    {
        var now = DateTimeOffset.UnixEpoch;
        var limiter = new RateLimiter(1, TimeSpan.FromMinutes(1), () => now);
        Assert.True(limiter.TryAcquire("a"));
        Assert.False(limiter.TryAcquire("a"));
        now = now.AddMinutes(1); // janela passou
        Assert.True(limiter.TryAcquire("a"));
    }
}
