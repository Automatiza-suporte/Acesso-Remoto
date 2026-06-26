namespace RemoteAccess.Common.Messages;

public sealed record HeartbeatMessage : IMessage
{
    public MessageType Type => MessageType.Heartbeat;

    public byte[] Serialize() => Array.Empty<byte>();

    public static HeartbeatMessage Deserialize(byte[] payload) => new();
}
