using System.Text;

namespace RemoteAccess.Common;

/// <summary>
/// DRY helpers for payload (de)serialization with a fixed convention:
/// little-endian primitives, UTF-8 length-prefixed strings, int-length-prefixed byte blocks.
/// </summary>
internal static class PayloadIo
{
    public static byte[] Write(Action<BinaryWriter> write)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            write(w);
        return ms.ToArray();
    }

    public static T Read<T>(byte[] payload, Func<BinaryReader, T> read)
    {
        using var ms = new MemoryStream(payload);
        using var r = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
        return read(r);
    }

    /// <summary>Writes an int length prefix followed by the raw bytes.</summary>
    public static void WriteBytes(this BinaryWriter w, byte[] data)
    {
        w.Write(data.Length);
        w.Write(data);
    }

    /// <summary>Reads an int length prefix and that many bytes.</summary>
    public static byte[] ReadBytes(this BinaryReader r)
    {
        int length = r.ReadInt32();
        return r.ReadBytes(length);
    }
}
