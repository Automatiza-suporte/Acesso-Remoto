namespace RemoteAccess.Common;

public static class RemoteCoordinates
{
    /// <summary>Maps a point in the displayed (scaled) image to a remote-screen pixel, clamped to bounds.</summary>
    public static (int X, int Y) ViewerToRemote(
        int viewerX, int viewerY,
        int displayWidth, int displayHeight,
        int remoteWidth, int remoteHeight)
    {
        if (displayWidth <= 0 || displayHeight <= 0 || remoteWidth <= 0 || remoteHeight <= 0)
            return (0, 0);

        int x = (int)Math.Round((double)viewerX / displayWidth * remoteWidth);
        int y = (int)Math.Round((double)viewerY / displayHeight * remoteHeight);

        x = Math.Clamp(x, 0, remoteWidth - 1);
        y = Math.Clamp(y, 0, remoteHeight - 1);
        return (x, y);
    }

    /// <summary>Maps a pixel coordinate to the 0–65535 absolute range used by SendInput.</summary>
    public static int ToAbsolute(int coordinate, int dimension)
    {
        if (dimension <= 1)
            return 0;
        return (int)Math.Round((double)coordinate * 65535 / (dimension - 1));
    }
}
