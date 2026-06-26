namespace RemoteAccess.Common.Messages;

/// <remarks>
/// The password is serialized in cleartext, so this message requires an already-encrypted
/// transport; the product relies on the VPN tunnel for confidentiality.
/// </remarks>
public sealed record AuthRequestMessage(string Password) : IMessage
{
    public MessageType Type => MessageType.AuthRequest;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Password));

    public static AuthRequestMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new AuthRequestMessage(r.ReadString()));
}
