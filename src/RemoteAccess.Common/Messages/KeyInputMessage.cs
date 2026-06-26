namespace RemoteAccess.Common.Messages;

/// <summary>A single key transition. VirtualKey is a Win32 VK_* code.</summary>
public sealed record KeyInputMessage(int VirtualKey, bool IsDown) : IMessage
{
    public MessageType Type => MessageType.KeyInput;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(VirtualKey);
        w.Write(IsDown);
    });

    public static KeyInputMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new KeyInputMessage(r.ReadInt32(), r.ReadBoolean()));
}
