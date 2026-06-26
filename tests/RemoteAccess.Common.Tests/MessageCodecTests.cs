using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests;

public class MessageCodecTests
{
    [Fact]
    public void Decode_Returns_Correct_Concrete_Type()
    {
        var original = new MouseInputMessage(100, 200, MouseButtons.Left, 0);
        IMessage decoded = MessageCodec.Decode(MessageType.MouseInput, original.Serialize());

        var mouse = Assert.IsType<MouseInputMessage>(decoded);
        Assert.Equal(100, mouse.X);
        Assert.Equal(200, mouse.Y);
    }

    [Fact]
    public void Decode_Handles_Every_Declared_MessageType()
    {
        foreach (MessageType type in Enum.GetValues<MessageType>())
        {
            byte[] payload = SamplePayloadFor(type);
            IMessage decoded = MessageCodec.Decode(type, payload);
            Assert.Equal(type, decoded.Type);
        }
    }

    [Fact]
    public void Decode_Throws_On_Unknown_Type()
    {
        Assert.Throws<NotSupportedException>(() => MessageCodec.Decode((MessageType)200, Array.Empty<byte>()));
    }

    private static byte[] SamplePayloadFor(MessageType type) => type switch
    {
        MessageType.AuthRequest => new AuthRequestMessage("p").Serialize(),
        MessageType.AuthResult => new AuthResultMessage(true).Serialize(),
        MessageType.ScreenInfo => new ScreenInfoMessage(1, 1).Serialize(),
        MessageType.FrameTile => new FrameTileMessage(new PixelRect(0, 0, 1, 1), new byte[] { 1 }).Serialize(),
        MessageType.MouseInput => new MouseInputMessage(0, 0, MouseButtons.None, 0).Serialize(),
        MessageType.KeyInput => new KeyInputMessage(65, true).Serialize(),
        MessageType.ClipboardUpdate => new ClipboardUpdateMessage("x").Serialize(),
        MessageType.FileOffer => new FileOfferMessage("f", 1).Serialize(),
        MessageType.FileChunk => new FileChunkMessage(0, new byte[] { 1 }).Serialize(),
        MessageType.FileEnd => new FileEndMessage("h").Serialize(),
        MessageType.Heartbeat => new HeartbeatMessage().Serialize(),
        MessageType.Disconnect => new DisconnectMessage("r").Serialize(),
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
