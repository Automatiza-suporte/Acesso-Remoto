using RemoteAccess.Viewer.Net;

namespace RemoteAccess.Viewer.Tests.Net;

public class HeartbeatWatchdogTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Not_Stale_Right_After_Activity()
    {
        var w = new HeartbeatWatchdog();
        w.Touch(T0);
        Assert.False(w.IsStale(T0.AddSeconds(2), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Stale_After_Timeout_Elapses()
    {
        var w = new HeartbeatWatchdog();
        w.Touch(T0);
        Assert.True(w.IsStale(T0.AddSeconds(11), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Touch_Resets_The_Timer()
    {
        var w = new HeartbeatWatchdog();
        w.Touch(T0);
        w.Touch(T0.AddSeconds(9));
        Assert.False(w.IsStale(T0.AddSeconds(10), TimeSpan.FromSeconds(10)));
    }
}
