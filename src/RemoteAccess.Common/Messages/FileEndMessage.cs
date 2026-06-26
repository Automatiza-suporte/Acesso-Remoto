namespace RemoteAccess.Common.Messages;

public sealed record FileEndMessage(string Sha256Hex) : IMessage
{
    public MessageType Type => MessageType.FileEnd;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Sha256Hex));

    public static FileEndMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new FileEndMessage(r.ReadString()));
}
