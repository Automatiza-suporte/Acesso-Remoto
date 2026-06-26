namespace RemoteAccess.Common.Messages;

/// <summary>One changed screen tile: its position/size plus JPEG-compressed pixels.</summary>
public sealed record FrameTileMessage(PixelRect Region, byte[] JpegBytes) : IMessage
{
    public MessageType Type => MessageType.FrameTile;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(Region.X);
        w.Write(Region.Y);
        w.Write(Region.Width);
        w.Write(Region.Height);
        w.WriteBytes(JpegBytes);
    });

    public static FrameTileMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r =>
        {
            var region = new PixelRect(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            var jpeg = r.ReadBytes();
            return new FrameTileMessage(region, jpeg);
        });
}
