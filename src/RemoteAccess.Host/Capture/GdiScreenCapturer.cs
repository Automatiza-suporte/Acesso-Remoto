using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RemoteAccess.Common;

namespace RemoteAccess.Host.Capture;

/// <summary>Captures the primary screen with GDI (BitBlt via Graphics.CopyFromScreen).</summary>
[SupportedOSPlatform("windows")]
public sealed class GdiScreenCapturer : IScreenCapturer, IDisposable
{
    private Bitmap _bitmap;
    private Graphics _graphics;

    public GdiScreenCapturer()
    {
        var (w, h) = ReadPrimaryScreenSize();
        _bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        _graphics = Graphics.FromImage(_bitmap);
    }

    public (int Width, int Height) ScreenSize => (_bitmap.Width, _bitmap.Height);

    public IReadOnlyList<CapturedTile> CaptureTiles(int tileSize)
    {
        EnsureSizeCurrent();

        _graphics.CopyFromScreen(0, 0, 0, 0, _bitmap.Size, CopyPixelOperation.SourceCopy);

        int w = _bitmap.Width, h = _bitmap.Height;
        var tiles = Tiling.TilesForRegion(new PixelRect(0, 0, w, h), tileSize, w, h);

        BitmapData data = _bitmap.LockBits(new Rectangle(0, 0, w, h),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var result = new List<CapturedTile>(tiles.Count);
            foreach (var tile in tiles)
            {
                var bgra = new byte[tile.Width * tile.Height * 4];
                int rowBytes = tile.Width * 4;
                for (int row = 0; row < tile.Height; row++)
                {
                    IntPtr src = data.Scan0 + (tile.Y + row) * data.Stride + tile.X * 4;
                    Marshal.Copy(src, bgra, row * rowBytes, rowBytes);
                }
                result.Add(new CapturedTile(tile, bgra));
            }
            return result;
        }
        finally
        {
            _bitmap.UnlockBits(data);
        }
    }

    private void EnsureSizeCurrent()
    {
        var (w, h) = ReadPrimaryScreenSize();
        if (w == _bitmap.Width && h == _bitmap.Height)
            return;
        _graphics.Dispose();
        _bitmap.Dispose();
        _bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        _graphics = Graphics.FromImage(_bitmap);
    }

    private static (int Width, int Height) ReadPrimaryScreenSize()
    {
        int w = GetSystemMetrics(SM_CXSCREEN);
        int h = GetSystemMetrics(SM_CYSCREEN);
        return (w, h);
    }

    public void Dispose()
    {
        _graphics.Dispose();
        _bitmap.Dispose();
    }

    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
}
