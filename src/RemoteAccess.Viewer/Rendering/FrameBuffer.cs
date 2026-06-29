using RemoteAccess.Common;

namespace RemoteAccess.Viewer.Rendering;

/// <summary>Holds the reconstructed remote screen as 32bpp BGRA and applies incoming tiles.</summary>
public sealed class FrameBuffer
{
    private readonly byte[] _bgra;
    private readonly object _lock = new();

    public int Width { get; }
    public int Height { get; }

    public FrameBuffer(int width, int height)
    {
        Width = width;
        Height = height;
        _bgra = new byte[width * height * 4];
    }

    /// <summary>Decodes a tile and copies its pixels into the buffer at the tile's position.</summary>
    public void ApplyTile(PixelRect region, byte[] encoded, Func<byte[], (int W, int H, byte[] Bgra)> decode)
    {
        var (tileW, tileH, tileBgra) = decode(encoded);
        int screenStride = Width * 4;
        int tileStride = tileW * 4;

        lock (_lock)
        {
            for (int row = 0; row < tileH; row++)
            {
                int destY = region.Y + row;
                if (destY < 0 || destY >= Height) continue;
                int destOffset = destY * screenStride + region.X * 4;
                int srcOffset = row * tileStride;
                int copyBytes = Math.Min(tileStride, screenStride - region.X * 4);
                if (copyBytes > 0)
                    Array.Copy(tileBgra, srcOffset, _bgra, destOffset, copyBytes);
            }
        }
    }

    /// <summary>Returns a copy of the full BGRA buffer (safe to hand to the UI thread).</summary>
    public byte[] Snapshot()
    {
        lock (_lock)
            return (byte[])_bgra.Clone();
    }
}
