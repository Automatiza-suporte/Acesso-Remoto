using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RemoteAccess.Host.Capture;

/// <summary>Encodes a captured tile's BGRA pixels to JPEG bytes.</summary>
[SupportedOSPlatform("windows")]
public static class JpegEncoder
{
    private static readonly ImageCodecInfo JpegCodec =
        ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

    public static byte[] Encode(CapturedTile tile, int quality)
    {
        int w = tile.Region.Width;
        int h = tile.Region.Height;

        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var rect = new Rectangle(0, 0, w, h);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            // Copy BGRA rows into the bitmap, respecting its stride.
            int rowBytes = w * 4;
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(tile.Bgra, y * rowBytes, data.Scan0 + y * data.Stride, rowBytes);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        using var encoderParams = new EncoderParameters(1);
        encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, (long)quality);

        using var ms = new MemoryStream();
        bitmap.Save(ms, JpegCodec, encoderParams);
        return ms.ToArray();
    }
}
