namespace RemoteAccess.Common.Messages;

public sealed record AuthRequestMessage(string Password) : IMessage
{
    public MessageType Type => MessageType.AuthRequest;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Password));

    public static AuthRequestMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new AuthRequestMessage(r.ReadString()));
}
