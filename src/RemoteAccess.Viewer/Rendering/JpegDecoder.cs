using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RemoteAccess.Viewer.Rendering;

/// <summary>Decodes JPEG bytes into raw 32bpp BGRA pixels.</summary>
[SupportedOSPlatform("windows")]
public static class JpegDecoder
{
    public static (int Width, int Height, byte[] Bgra) Decode(byte[] jpeg)
    {
        using var ms = new MemoryStream(jpeg);
        using var bitmap = new Bitmap(ms);
        int w = bitmap.Width, h = bitmap.Height;

        var bgra = new byte[w * h * 4];
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = w * 4;
            for (int y = 0; y < h; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, bgra, y * rowBytes, rowBytes);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return (w, h, bgra);
    }
}
