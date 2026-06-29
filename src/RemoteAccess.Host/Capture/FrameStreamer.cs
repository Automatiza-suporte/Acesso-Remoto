using RemoteAccess.Common.Messages;

namespace RemoteAccess.Host.Capture;

/// <summary>Turns one screen capture into FrameTile messages for the tiles that changed.</summary>
public sealed class FrameStreamer
{
    private readonly IScreenCapturer _capturer;
    private readonly int _tileSize;
    private readonly int _quality;
    private readonly Func<CapturedTile, byte[]> _encode;
    private readonly FrameDiffer _differ = new();

    /// <param name="encode">Encodes a tile to bytes. Defaults to JPEG; injectable for testing.</param>
    public FrameStreamer(IScreenCapturer capturer, int tileSize, int quality,
        Func<CapturedTile, byte[]>? encode = null)
    {
        _capturer = capturer;
        _tileSize = tileSize;
        _quality = quality;
        _encode = encode ?? (tile => JpegEncoder.Encode(tile, quality));
    }

    /// <summary>Captures, diffs, and returns one FrameTileMessage per changed tile.</summary>
    public IReadOnlyList<FrameTileMessage> NextFrame()
    {
        var tiles = _capturer.CaptureTiles(_tileSize);
        var changed = _differ.ChangedTiles(tiles);

        var messages = new List<FrameTileMessage>(changed.Count);
        foreach (var tile in changed)
            messages.Add(new FrameTileMessage(tile.Region, _encode(tile)));
        return messages;
    }

    /// <summary>Forces the next frame to be treated as fully new.</summary>
    public void ResetDiff() => _differ.Reset();
}
