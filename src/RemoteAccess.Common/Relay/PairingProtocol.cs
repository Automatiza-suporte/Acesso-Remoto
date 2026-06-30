using System.Text;

namespace RemoteAccess.Common.Relay;

public enum PairingOp : byte
{
    Register = 1,
    Registered = 2,
    Join = 3,
    Paired = 4,
    Error = 5,
}

/// <summary>Frames de controle do pareamento: [1 byte op][texto UTF-8].</summary>
public static class PairingProtocol
{
    public static byte[] EncodeRegister() => Encode(PairingOp.Register, "");
    public static byte[] EncodeRegistered(string code) => Encode(PairingOp.Registered, code);
    public static byte[] EncodeJoin(string code) => Encode(PairingOp.Join, code);
    public static byte[] EncodePaired() => Encode(PairingOp.Paired, "");
    public static byte[] EncodeError(string reason) => Encode(PairingOp.Error, reason);

    public static (PairingOp Op, string Text) Decode(byte[] frame)
    {
        if (frame.Length < 1)
            throw new FormatException("Frame de pareamento vazio.");
        var op = (PairingOp)frame[0];
        var text = frame.Length > 1 ? Encoding.UTF8.GetString(frame, 1, frame.Length - 1) : "";
        return (op, text);
    }

    private static byte[] Encode(PairingOp op, string text)
    {
        var textBytes = Encoding.UTF8.GetBytes(text);
        var frame = new byte[1 + textBytes.Length];
        frame[0] = (byte)op;
        Array.Copy(textBytes, 0, frame, 1, textBytes.Length);
        return frame;
    }
}
