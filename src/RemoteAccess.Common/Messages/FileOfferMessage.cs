namespace RemoteAccess.Common.Messages;

public sealed record FileOfferMessage(string FileName, long SizeBytes) : IMessage
{
    public MessageType Type => MessageType.FileOffer;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(FileName);
        w.Write(SizeBytes);
    });

    public static FileOfferMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new FileOfferMessage(r.ReadString(), r.ReadInt64()));
}
