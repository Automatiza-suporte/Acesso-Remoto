namespace RemoteAccess.Common.Messages;

public sealed record FileChunkMessage(int Sequence, byte[] Data) : IMessage
{
    public MessageType Type => MessageType.FileChunk;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(Sequence);
        w.WriteBytes(Data);
    });

    public static FileChunkMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r =>
        {
            int seq = r.ReadInt32();
            byte[] data = r.ReadBytes();
            return new FileChunkMessage(seq, data);
        });
}
