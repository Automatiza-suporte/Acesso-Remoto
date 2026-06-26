using RemoteAccess.Common;

namespace RemoteAccess.Host.Capture;

/// <summary>Captures the primary screen as a grid of tiles.</summary>
public interface IScreenCapturer
{
    /// <summary>Current primary screen size in pixels.</summary>
    (int Width, int Height) ScreenSize { get; }

    /// <summary>Captures the whole screen and returns it split into <paramref name="tileSize"/> tiles.</summary>
    IReadOnlyList<CapturedTile> CaptureTiles(int tileSize);
}
