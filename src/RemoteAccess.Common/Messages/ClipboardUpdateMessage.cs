namespace RemoteAccess.Common.Messages;

public sealed record ClipboardUpdateMessage(string Text) : IMessage
{
    public MessageType Type => MessageType.ClipboardUpdate;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Text));

    public static ClipboardUpdateMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new ClipboardUpdateMessage(r.ReadString()));
}
