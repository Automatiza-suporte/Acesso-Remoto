using RemoteAccess.Host.Input;

namespace RemoteAccess.Host.Tests.Input;

public class InputInjectorTests
{
    [Fact]
    public void ToAbsolutePoint_Maps_Origin_To_Zero()
    {
        var (ax, ay) = InputInjector.ToAbsolutePoint(0, 0, screenWidth: 1920, screenHeight: 1080);
        Assert.Equal(0, ax);
        Assert.Equal(0, ay);
    }

    [Fact]
    public void ToAbsolutePoint_Maps_BottomRight_To_Max()
    {
        var (ax, ay) = InputInjector.ToAbsolutePoint(1919, 1079, 1920, 1080);
        Assert.Equal(65535, ax);
        Assert.Equal(65535, ay);
    }
}
