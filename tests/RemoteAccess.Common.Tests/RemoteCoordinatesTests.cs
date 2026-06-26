using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class RemoteCoordinatesTests
{
    [Fact]
    public void ViewerToRemote_Maps_Center_To_Center()
    {
        var (x, y) = RemoteCoordinates.ViewerToRemote(
            viewerX: 400, viewerY: 300,
            displayWidth: 800, displayHeight: 600,
            remoteWidth: 1920, remoteHeight: 1080);

        Assert.Equal(960, x);
        Assert.Equal(540, y);
    }

    [Fact]
    public void ViewerToRemote_Clamps_To_Screen_Bounds()
    {
        var (x, y) = RemoteCoordinates.ViewerToRemote(
            viewerX: 1000, viewerY: -50,
            displayWidth: 800, displayHeight: 600,
            remoteWidth: 1920, remoteHeight: 1080);

        Assert.Equal(1919, x);   // clamped to remoteWidth - 1
        Assert.Equal(0, y);      // clamped to 0
    }

    [Fact]
    public void ViewerToRemote_Returns_Origin_For_Zero_Display()
    {
        var (x, y) = RemoteCoordinates.ViewerToRemote(10, 10, 0, 0, 1920, 1080);
        Assert.Equal(0, x);
        Assert.Equal(0, y);
    }

    [Fact]
    public void ViewerToRemote_Returns_Origin_For_NonPositive_Remote_Dimensions()
    {
        var (x, y) = RemoteCoordinates.ViewerToRemote(10, 10, 800, 600, 0, 1080);
        Assert.Equal(0, x);
        Assert.Equal(0, y);
    }

    [Fact]
    public void ToAbsolute_Maps_Endpoints_And_Midpoint()
    {
        Assert.Equal(0, RemoteCoordinates.ToAbsolute(0, 1920));
        Assert.Equal(65535, RemoteCoordinates.ToAbsolute(1919, 1920));
        Assert.Equal(32785, RemoteCoordinates.ToAbsolute(960, 1920));
    }
}
