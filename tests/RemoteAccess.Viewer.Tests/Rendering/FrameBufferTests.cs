using RemoteAccess.Common;
using RemoteAccess.Viewer.Rendering;

namespace RemoteAccess.Viewer.Tests.Rendering;

public class FrameBufferTests
{
    // Decoder stub: interprets the "jpeg" bytes as already-raw BGRA of a known size.
    private static (int, int, byte[]) FakeDecode(byte[] data, int w, int h) => (w, h, data);

    [Fact]
    public void ApplyTile_Writes_Pixels_At_The_Tile_Offset()
    {
        // 2x2 screen, 4 bytes per pixel = 16 bytes, initially zero.
        var buffer = new FrameBuffer(2, 2);

        // A 1x1 tile at (1,0) with one white pixel.
        byte[] whitePixel = { 255, 255, 255, 255 };
        buffer.ApplyTile(new PixelRect(1, 0, 1, 1), whitePixel, jpeg => FakeDecode(jpeg, 1, 1));

        byte[] snapshot = buffer.Snapshot();
        // Pixel (1,0) starts at byte offset (0*rowStride + 1*4) = 4.
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, snapshot[4..8]);
        // Pixel (0,0) untouched.
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, snapshot[0..4]);
    }

    [Fact]
    public void ApplyTile_Writes_Multiple_Rows_At_Correct_Stride()
    {
        var buffer = new FrameBuffer(2, 2);
        // 1x2 tile at (0,0): two stacked pixels A (row0) and B (row1).
        byte[] twoRows = { 1, 1, 1, 1,   2, 2, 2, 2 };
        buffer.ApplyTile(new PixelRect(0, 0, 1, 2), twoRows, jpeg => FakeDecode(jpeg, 1, 2));

        byte[] s = buffer.Snapshot();
        Assert.Equal(new byte[] { 1, 1, 1, 1 }, s[0..4]);     // (0,0)
        Assert.Equal(new byte[] { 2, 2, 2, 2 }, s[8..12]);    // (0,1) -> offset row1(8) + col0
    }

    [Fact]
    public void Snapshot_Returns_A_Copy()
    {
        var buffer = new FrameBuffer(1, 1);
        byte[] first = buffer.Snapshot();
        buffer.ApplyTile(new PixelRect(0, 0, 1, 1), new byte[] { 9, 9, 9, 9 }, j => FakeDecode(j, 1, 1));
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, first); // earlier snapshot not mutated
    }
}
