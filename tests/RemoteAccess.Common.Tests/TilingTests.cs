using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class TilingTests
{
    [Fact]
    public void TilesForRegion_Covers_Region_With_Clamped_Edge_Tiles()
    {
        // A 300x300 region at origin on a 1920x1080 screen, tile size 256,
        // touches a 2x2 block of grid cells. The right/bottom cells are clamped.
        var tiles = Tiling.TilesForRegion(
            new PixelRect(0, 0, 300, 300), tileSize: 256, screenWidth: 1920, screenHeight: 1080);

        Assert.Equal(4, tiles.Count);
        Assert.Contains(new PixelRect(0, 0, 256, 256), tiles);
        Assert.Contains(new PixelRect(256, 0, 256, 256), tiles);
        Assert.Contains(new PixelRect(0, 256, 256, 256), tiles);
        Assert.Contains(new PixelRect(256, 256, 256, 256), tiles);
    }

    [Fact]
    public void TilesForRegion_Clamps_Tile_Size_At_Screen_Edge()
    {
        // Screen is 300x300, tile size 256 -> the second column/row tiles are only 44 wide/tall.
        var tiles = Tiling.TilesForRegion(
            new PixelRect(0, 0, 300, 300), tileSize: 256, screenWidth: 300, screenHeight: 300);

        Assert.Contains(new PixelRect(256, 0, 44, 256), tiles);
        Assert.Contains(new PixelRect(0, 256, 256, 44), tiles);
        Assert.Contains(new PixelRect(256, 256, 44, 44), tiles);
    }

    [Fact]
    public void DistinctTiles_Deduplicates_Cells_Shared_By_Two_Regions()
    {
        // Two overlapping regions that both touch the (0,0) tile.
        var regions = new[]
        {
            new PixelRect(0, 0, 100, 100),
            new PixelRect(50, 50, 100, 100),
        };

        var tiles = Tiling.DistinctTiles(regions, tileSize: 256, screenWidth: 1920, screenHeight: 1080);

        Assert.Single(tiles);
        Assert.Equal(new PixelRect(0, 0, 256, 256), tiles[0]);
    }
}
