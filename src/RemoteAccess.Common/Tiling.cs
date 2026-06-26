namespace RemoteAccess.Common;

/// <summary>Converts changed screen regions into fixed grid tiles for encoding.</summary>
public static class Tiling
{
    /// <summary>Returns the grid-aligned tiles a region overlaps, clamped to the screen bounds.</summary>
    public static IReadOnlyList<PixelRect> TilesForRegion(
        PixelRect region, int tileSize, int screenWidth, int screenHeight)
    {
        var result = new List<PixelRect>();
        if (region.Width <= 0 || region.Height <= 0 || tileSize <= 0)
            return result;

        int left = Math.Max(0, region.X);
        int top = Math.Max(0, region.Y);
        int right = Math.Min(screenWidth, region.X + region.Width);
        int bottom = Math.Min(screenHeight, region.Y + region.Height);
        if (right <= left || bottom <= top)
            return result;

        int startCol = left / tileSize;
        int endCol = (right - 1) / tileSize;
        int startRow = top / tileSize;
        int endRow = (bottom - 1) / tileSize;

        for (int row = startRow; row <= endRow; row++)
        {
            for (int col = startCol; col <= endCol; col++)
            {
                int x = col * tileSize;
                int y = row * tileSize;
                int w = Math.Min(tileSize, screenWidth - x);
                int h = Math.Min(tileSize, screenHeight - y);
                if (w > 0 && h > 0)
                    result.Add(new PixelRect(x, y, w, h));
            }
        }
        return result;
    }

    /// <summary>Union of tiles across many regions, with duplicate cells removed.</summary>
    public static IReadOnlyList<PixelRect> DistinctTiles(
        IEnumerable<PixelRect> regions, int tileSize, int screenWidth, int screenHeight)
    {
        var seen = new HashSet<(int X, int Y)>();
        var result = new List<PixelRect>();
        foreach (var region in regions)
        {
            foreach (var tile in TilesForRegion(region, tileSize, screenWidth, screenHeight))
            {
                if (seen.Add((tile.X, tile.Y)))
                    result.Add(tile);
            }
        }
        return result;
    }
}
