using RemoteAccess.Common.Messages;
using RemoteAccess.Viewer.Input;

namespace RemoteAccess.Viewer.Tests.Input;

public class InputTranslatorTests
{
    [Fact]
    public void TranslateMouse_Maps_Center_To_Remote_Center()
    {
        var msg = InputTranslator.TranslateMouse(
            viewerX: 400, viewerY: 300,
            displayWidth: 800, displayHeight: 600,
            remoteWidth: 1920, remoteHeight: 1080,
            buttons: MouseButtons.Left, wheelDelta: 0);

        Assert.Equal(960, msg.X);
        Assert.Equal(540, msg.Y);
        Assert.Equal(MouseButtons.Left, msg.Buttons);
    }

    [Fact]
    public void TranslateMouse_Carries_Wheel_Delta()
    {
        var msg = InputTranslator.TranslateMouse(0, 0, 800, 600, 1920, 1080, MouseButtons.None, 120);
        Assert.Equal(120, msg.WheelDelta);
    }

    [Fact]
    public void TranslateKey_Builds_KeyInput()
    {
        var down = InputTranslator.TranslateKey(0x41, isDown: true);
        Assert.Equal(0x41, down.VirtualKey);
        Assert.True(down.IsDown);
    }
}
