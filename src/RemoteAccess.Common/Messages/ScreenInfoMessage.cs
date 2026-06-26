namespace RemoteAccess.Common.Messages;

public sealed record ScreenInfoMessage(int Width, int Height) : IMessage
{
    public MessageType Type => MessageType.ScreenInfo;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(Width);
        w.Write(Height);
    });

    public static ScreenInfoMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new ScreenInfoMessage(r.ReadInt32(), r.ReadInt32()));
}
