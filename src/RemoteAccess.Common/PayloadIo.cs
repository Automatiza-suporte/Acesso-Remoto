using System.Text;

namespace RemoteAccess.Common;

/// <summary>
/// DRY helpers for payload (de)serialization with a fixed convention:
/// little-endian primitives, UTF-8 length-prefixed strings, int-length-prefixed byte blocks.
/// </summary>
// Endianness note: payload primitives here are little-endian (BinaryWriter/BinaryReader),
// whereas the Protocol frame length is big-endian. A non-.NET client must honor both.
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
        T result = read(r);
        if (ms.Position != ms.Length)
            throw new InvalidDataException($"Payload had {ms.Length - ms.Position} unconsumed bytes.");
        return result;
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
        if (length < 0)
            throw new InvalidDataException($"Negative byte-block length: {length}");
        byte[] data = r.ReadBytes(length);
        if (data.Length != length)
            throw new EndOfStreamException($"Expected {length} bytes, got {data.Length}.");
        return data;
    }
}
