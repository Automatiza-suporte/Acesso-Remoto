using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests.Messages;

public class ClipboardAndFrameTileTests
{
    [Fact]
    public void ClipboardUpdate_RoundTrips_Unicode()
    {
        var msg = new ClipboardUpdateMessage("olá — café ☕");
        var back = ClipboardUpdateMessage.Deserialize(msg.Serialize());
        Assert.Equal("olá — café ☕", back.Text);
        Assert.Equal(MessageType.ClipboardUpdate, msg.Type);
    }

    [Fact]
    public void FrameTile_RoundTrips_Rect_And_Bytes()
    {
        byte[] jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        var msg = new FrameTileMessage(new PixelRect(256, 0, 256, 200), jpeg);

        var back = FrameTileMessage.Deserialize(msg.Serialize());

        Assert.Equal(new PixelRect(256, 0, 256, 200), back.Region);
        Assert.Equal(jpeg, back.JpegBytes);
        Assert.Equal(MessageType.FrameTile, msg.Type);
    }
}
