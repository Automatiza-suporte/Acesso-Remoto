namespace RemoteAccess.Common.Messages;

/// <summary>Mouse buttons held in a frame. Combine with bitwise OR.</summary>
[Flags]
public enum MouseButtons : byte
{
    None = 0,
    Left = 1,
    Right = 2,
    Middle = 4,
}

/// <summary>X/Y are absolute pixel coordinates on the remote screen.</summary>
public sealed record MouseInputMessage(int X, int Y, MouseButtons Buttons, int WheelDelta) : IMessage
{
    public MessageType Type => MessageType.MouseInput;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(X);
        w.Write(Y);
        w.Write((byte)Buttons);
        w.Write(WheelDelta);
    });

    public static MouseInputMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new MouseInputMessage(
            r.ReadInt32(),
            r.ReadInt32(),
            (MouseButtons)r.ReadByte(),
            r.ReadInt32()));
}
