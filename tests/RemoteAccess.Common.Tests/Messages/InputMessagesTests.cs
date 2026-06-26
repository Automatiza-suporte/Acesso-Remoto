using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests.Messages;

public class InputMessagesTests
{
    [Fact]
    public void MouseInput_RoundTrips_With_Multiple_Buttons()
    {
        var msg = new MouseInputMessage(
            X: 640, Y: 480,
            Buttons: MouseButtons.Left | MouseButtons.Right,
            WheelDelta: -120);

        var back = MouseInputMessage.Deserialize(msg.Serialize());

        Assert.Equal(640, back.X);
        Assert.Equal(480, back.Y);
        Assert.Equal(MouseButtons.Left | MouseButtons.Right, back.Buttons);
        Assert.Equal(-120, back.WheelDelta);
        Assert.Equal(MessageType.MouseInput, msg.Type);
    }

    [Fact]
    public void KeyInput_RoundTrips()
    {
        var msg = new KeyInputMessage(VirtualKey: 0x41, IsDown: true);
        var back = KeyInputMessage.Deserialize(msg.Serialize());

        Assert.Equal(0x41, back.VirtualKey);
        Assert.True(back.IsDown);
        Assert.Equal(MessageType.KeyInput, msg.Type);
    }
}
