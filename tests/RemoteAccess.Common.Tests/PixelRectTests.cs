using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class PixelRectTests
{
    [Fact]
    public void Stores_Components_And_Compares_By_Value()
    {
        var a = new PixelRect(10, 20, 100, 50);
        var b = new PixelRect(10, 20, 100, 50);

        Assert.Equal(10, a.X);
        Assert.Equal(20, a.Y);
        Assert.Equal(100, a.Width);
        Assert.Equal(50, a.Height);
        Assert.Equal(a, b);
    }
}
