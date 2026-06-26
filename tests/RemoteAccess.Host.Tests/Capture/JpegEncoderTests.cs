using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RemoteAccess.Common;
using RemoteAccess.Host.Capture;

namespace RemoteAccess.Host.Tests.Capture;

public class JpegEncoderTests
{
    private static CapturedTile MakeTile(int width, int height)
    {
        // Solid red BGRA buffer.
        var bgra = new byte[width * height * 4];
        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i + 0] = 0;     // B
            bgra[i + 1] = 0;     // G
            bgra[i + 2] = 255;   // R
            bgra[i + 3] = 255;   // A
        }
        return new CapturedTile(new PixelRect(0, 0, width, height), bgra);
    }

    [Fact]
    public void Encode_Produces_Jpeg_Magic_Bytes()
    {
        byte[] jpeg = JpegEncoder.Encode(MakeTile(32, 16), quality: 75);

        // JPEG starts with FF D8 FF.
        Assert.True(jpeg.Length > 3);
        Assert.Equal(0xFF, jpeg[0]);
        Assert.Equal(0xD8, jpeg[1]);
        Assert.Equal(0xFF, jpeg[2]);
    }

    [Fact]
    public void Encoded_Jpeg_Decodes_To_Original_Dimensions()
    {
        byte[] jpeg = JpegEncoder.Encode(MakeTile(40, 24), quality: 75);

        using var ms = new MemoryStream(jpeg);
        using var decoded = new Bitmap(ms);
        Assert.Equal(40, decoded.Width);
        Assert.Equal(24, decoded.Height);
    }
}
