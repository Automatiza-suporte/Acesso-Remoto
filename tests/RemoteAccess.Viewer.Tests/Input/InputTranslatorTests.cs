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

    [Fact]
    public void TranslatePointer_Maps_Center_With_Matching_Aspect()
    {
        var msg = InputTranslator.TranslatePointer(960, 540, 1920, 1080, 1920, 1080, MouseButtons.None, 0);
        Assert.NotNull(msg);
        Assert.Equal(960, msg!.X);
        Assert.Equal(540, msg.Y);
    }

    [Fact]
    public void TranslatePointer_Maps_Center_With_Pillarbox()
    {
        // 2:1 element, 16:9 remote -> bars on left/right; center still maps to remote center.
        var msg = InputTranslator.TranslatePointer(1000, 500, 2000, 1000, 1920, 1080, MouseButtons.None, 0);
        Assert.NotNull(msg);
        Assert.Equal(960, msg!.X);
        Assert.Equal(540, msg.Y);
    }

    [Fact]
    public void TranslatePointer_Returns_Null_On_Letterbox_Bar()
    {
        // x=50 is within the ~111px left bar -> outside content.
        var msg = InputTranslator.TranslatePointer(50, 500, 2000, 1000, 1920, 1080, MouseButtons.None, 0);
        Assert.Null(msg);
    }
}
