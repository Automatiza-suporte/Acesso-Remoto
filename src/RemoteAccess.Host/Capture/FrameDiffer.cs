namespace RemoteAccess.Host.Capture;

/// <summary>Returns the tiles whose pixels changed since the previous frame.</summary>
public sealed class FrameDiffer
{
    private readonly Dictionary<(int X, int Y), ulong> _previous = new();

    public IReadOnlyList<CapturedTile> ChangedTiles(IReadOnlyList<CapturedTile> current)
    {
        var changed = new List<CapturedTile>();
        foreach (var tile in current)
        {
            var key = (tile.Region.X, tile.Region.Y);
            ulong hash = TileHasher.Hash(tile.Bgra);
            if (!_previous.TryGetValue(key, out ulong prev) || prev != hash)
            {
                changed.Add(tile);
                _previous[key] = hash;
            }
        }
        return changed;
    }

    /// <summary>Forget all history so the next frame is treated as fully new (e.g. after a resolution change).</summary>
    public void Reset() => _previous.Clear();
}
