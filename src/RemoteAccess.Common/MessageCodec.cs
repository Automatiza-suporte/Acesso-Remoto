using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common;

/// <summary>Maps a wire (type, payload) pair to its concrete <see cref="IMessage"/>.</summary>
public static class MessageCodec
{
    public static IMessage Decode(MessageType type, byte[] payload) => type switch
    {
        MessageType.AuthRequest => AuthRequestMessage.Deserialize(payload),
        MessageType.AuthResult => AuthResultMessage.Deserialize(payload),
        MessageType.ScreenInfo => ScreenInfoMessage.Deserialize(payload),
        MessageType.FrameTile => FrameTileMessage.Deserialize(payload),
        MessageType.MouseInput => MouseInputMessage.Deserialize(payload),
        MessageType.KeyInput => KeyInputMessage.Deserialize(payload),
        MessageType.ClipboardUpdate => ClipboardUpdateMessage.Deserialize(payload),
        MessageType.FileOffer => FileOfferMessage.Deserialize(payload),
        MessageType.FileChunk => FileChunkMessage.Deserialize(payload),
        MessageType.FileEnd => FileEndMessage.Deserialize(payload),
        MessageType.Heartbeat => HeartbeatMessage.Deserialize(payload),
        MessageType.Disconnect => DisconnectMessage.Deserialize(payload),
        _ => throw new NotSupportedException($"Unknown message type: {type}"),
    };
}
