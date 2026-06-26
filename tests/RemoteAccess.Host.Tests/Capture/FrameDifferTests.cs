using RemoteAccess.Common;
using RemoteAccess.Host.Capture;

namespace RemoteAccess.Host.Tests.Capture;

public class FrameDifferTests
{
    private static CapturedTile Tile(int x, int y, params byte[] pixels) =>
        new(new PixelRect(x, y, 1, 1), pixels);

    [Fact]
    public void First_Frame_Reports_All_Tiles_Changed()
    {
        var differ = new FrameDiffer();
        var tiles = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };

        var changed = differ.ChangedTiles(tiles);

        Assert.Equal(2, changed.Count);
    }

    [Fact]
    public void Unchanged_Tiles_Are_Not_Reported_Second_Time()
    {
        var differ = new FrameDiffer();
        var frame1 = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };
        differ.ChangedTiles(frame1);

        // Same pixels => nothing changed.
        var frame2 = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };
        var changed = differ.ChangedTiles(frame2);

        Assert.Empty(changed);
    }

    [Fact]
    public void Only_The_Modified_Tile_Is_Reported()
    {
        var differ = new FrameDiffer();
        differ.ChangedTiles(new[] { Tile(0, 0, 1), Tile(256, 0, 2) });

        var changed = differ.ChangedTiles(new[] { Tile(0, 0, 1), Tile(256, 0, 99) });

        Assert.Single(changed);
        Assert.Equal(256, changed[0].Region.X);
    }
}
