using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class ClipboardGuardTests
{
    [Fact]
    public void Sends_New_Text_By_Default()
    {
        var guard = new ClipboardGuard();
        Assert.True(guard.ShouldSend("hello"));
    }

    [Fact]
    public void Does_Not_Echo_Text_That_Was_Just_Applied()
    {
        var guard = new ClipboardGuard();
        guard.MarkApplied("from remote");
        Assert.False(guard.ShouldSend("from remote"));
    }

    [Fact]
    public void Sends_Again_When_Text_Differs_From_Last()
    {
        var guard = new ClipboardGuard();
        guard.MarkApplied("from remote");
        Assert.True(guard.ShouldSend("something new"));
    }

    [Fact]
    public void Does_Not_Resend_Text_We_Already_Sent()
    {
        var guard = new ClipboardGuard();
        guard.MarkSent("local copy");
        Assert.False(guard.ShouldSend("local copy"));
    }
}
