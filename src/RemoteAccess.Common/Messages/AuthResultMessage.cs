namespace RemoteAccess.Common.Messages;

public sealed record AuthResultMessage(bool Ok) : IMessage
{
    public MessageType Type => MessageType.AuthResult;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Ok));

    public static AuthResultMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new AuthResultMessage(r.ReadBoolean()));
}
