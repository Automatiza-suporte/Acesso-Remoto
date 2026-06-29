using System.Drawing;
using System.Drawing.Imaging;
using RemoteAccess.Viewer.Rendering;

namespace RemoteAccess.Viewer.Tests.Rendering;

public class JpegDecoderTests
{
    private static byte[] MakeJpeg(int width, int height)
    {
        using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.FromArgb(255, 10, 20, 30));
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Jpeg);
        return ms.ToArray();
    }

    [Fact]
    public void Decode_Returns_Dimensions_And_Bgra_Length()
    {
        var (w, h, bgra) = JpegDecoder.Decode(MakeJpeg(32, 24));
        Assert.Equal(32, w);
        Assert.Equal(24, h);
        Assert.Equal(32 * 24 * 4, bgra.Length);
    }
}
