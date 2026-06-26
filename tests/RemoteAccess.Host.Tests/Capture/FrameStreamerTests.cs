using RemoteAccess.Common;
using RemoteAccess.Common.Messages;
using RemoteAccess.Host.Capture;

namespace RemoteAccess.Host.Tests.Capture;

public class FrameStreamerTests
{
    private sealed class FakeCapturer : IScreenCapturer
    {
        private readonly Queue<IReadOnlyList<CapturedTile>> _frames;
        public FakeCapturer(params IReadOnlyList<CapturedTile>[] frames) => _frames = new(frames);
        public (int Width, int Height) ScreenSize => (512, 256);
        public IReadOnlyList<CapturedTile> CaptureTiles(int tileSize) => _frames.Dequeue();
    }

    private static CapturedTile Tile(int x, int y, byte marker) =>
        new(new PixelRect(x, y, 2, 1), new byte[] { marker, marker, marker, marker, marker, marker, marker, marker });

    [Fact]
    public void First_Frame_Emits_A_Message_Per_Tile()
    {
        var capturer = new FakeCapturer(new[] { Tile(0, 0, 1), Tile(256, 0, 2) });
        // Encoder stub: returns the tile's first byte so we can identify it.
        var streamer = new FrameStreamer(capturer, tileSize: 256, quality: 75,
            encode: tile => new[] { tile.Bgra[0] });

        var messages = streamer.NextFrame();

        Assert.Equal(2, messages.Count);
        Assert.All(messages, m => Assert.Equal(MessageType.FrameTile, m.Type));
    }

    [Fact]
    public void Second_Identical_Frame_Emits_Nothing()
    {
        var frame = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };
        var same = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };
        var capturer = new FakeCapturer(frame, same);
        var streamer = new FrameStreamer(capturer, 256, 75, tile => tile.Bgra);

        streamer.NextFrame();
        var second = streamer.NextFrame();

        Assert.Empty(second);
    }

    [Fact]
    public void Message_Carries_Tile_Region_And_Encoded_Bytes()
    {
        var capturer = new FakeCapturer(new[] { Tile(256, 0, 7) });
        var streamer = new FrameStreamer(capturer, 256, 75, tile => new byte[] { tile.Bgra[0], 0xAB });

        var msg = (FrameTileMessage)streamer.NextFrame().Single();

        Assert.Equal(new PixelRect(256, 0, 2, 1), msg.Region);
        Assert.Equal(new byte[] { 7, 0xAB }, msg.JpegBytes);
    }
}
