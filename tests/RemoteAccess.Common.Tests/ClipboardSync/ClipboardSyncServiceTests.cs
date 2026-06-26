using RemoteAccess.Common.Messages;
using RemoteAccess.Common.ClipboardSync;

namespace RemoteAccess.Common.Tests.ClipboardSync;

public class ClipboardSyncServiceTests
{
    private sealed class FakeClipboard : IClipboardAccess
    {
        public string Current = "";
        public string GetText() => Current;
        public void SetText(string text) => Current = text;
    }

    [Fact]
    public void Local_Change_Produces_An_Update_Message()
    {
        var clip = new FakeClipboard { Current = "copied locally" };
        var service = new ClipboardSyncService(clip);

        var msg = service.OnLocalClipboardChanged();

        Assert.NotNull(msg);
        Assert.Equal("copied locally", msg!.Text);
    }

    [Fact]
    public void Applying_Remote_Update_Sets_Clipboard_And_Suppresses_Echo()
    {
        var clip = new FakeClipboard();
        var service = new ClipboardSyncService(clip);

        service.ApplyRemote(new ClipboardUpdateMessage("from operator"));
        Assert.Equal("from operator", clip.Current);

        // The local listener now fires for the text we just applied -> must NOT echo.
        var echo = service.OnLocalClipboardChanged();
        Assert.Null(echo);
    }

    [Fact]
    public void Distinct_Local_Change_After_Apply_Still_Sends()
    {
        var clip = new FakeClipboard();
        var service = new ClipboardSyncService(clip);
        service.ApplyRemote(new ClipboardUpdateMessage("from operator"));

        clip.Current = "newly copied";
        var msg = service.OnLocalClipboardChanged();

        Assert.NotNull(msg);
        Assert.Equal("newly copied", msg!.Text);
    }
}
