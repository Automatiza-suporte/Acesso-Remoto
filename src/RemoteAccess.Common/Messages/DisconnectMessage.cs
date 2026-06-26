namespace RemoteAccess.Common.Messages;

public sealed record DisconnectMessage(string Reason) : IMessage
{
    public MessageType Type => MessageType.Disconnect;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Reason));

    public static DisconnectMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new DisconnectMessage(r.ReadString()));
}
