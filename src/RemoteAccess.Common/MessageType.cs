namespace RemoteAccess.Common;

/// <summary>Wire identifier for each protocol message. Serialized as a single byte.</summary>
public enum MessageType : byte
{
    AuthRequest = 1,
    AuthResult = 2,
    ScreenInfo = 3,
    FrameTile = 4,
    MouseInput = 5,
    KeyInput = 6,
    ClipboardUpdate = 7,
    FileOffer = 8,
    FileChunk = 9,
    FileEnd = 10,
    Heartbeat = 11,
    Disconnect = 12,
}
