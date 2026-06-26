using System.Buffers.Binary;

namespace RemoteAccess.Common;

/// <summary>Length-prefixed message framing over a byte stream.</summary>
/// <remarks>
/// Mixed-endian convention (intentional): the 4-byte frame length is big-endian, while message
/// payloads (serialized via PayloadIo/BinaryWriter) are little-endian. Any non-.NET client must follow both.
/// </remarks>
public static class Protocol
{
    /// <summary>Hard cap so a malformed length cannot allocate unbounded memory (64 MB).</summary>
    public const int MaxMessageSize = 64 * 1024 * 1024;

    /// <summary>Frames a message: [4-byte big-endian length][type byte][payload].</summary>
    public static byte[] Encode(MessageType type, ReadOnlySpan<byte> payload)
    {
        var buffer = new byte[4 + 1 + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(buffer, 1 + payload.Length);
        buffer[4] = (byte)type;
        payload.CopyTo(buffer.AsSpan(5));
        return buffer;
    }

    /// <summary>
    /// Reads one framed message. Returns null on a clean end-of-stream (no bytes left).
    /// Throws <see cref="EndOfStreamException"/> if the stream ends mid-message.
    /// </summary>
    public static async Task<(MessageType Type, byte[] Payload)?> ReadAsync(
        Stream stream, CancellationToken ct = default)
    {
        var lengthBuffer = new byte[4];
        if (!await ReadExactlyAsync(stream, lengthBuffer, ct))
            return null; // clean EOF before any byte of a new message

        int length = BinaryPrimitives.ReadInt32BigEndian(lengthBuffer);
        if (length < 1 || length > MaxMessageSize)
            throw new InvalidDataException($"Invalid message length: {length}");

        var body = new byte[length];
        if (!await ReadExactlyAsync(stream, body, ct))
            throw new EndOfStreamException("Stream ended mid-message.");

        var type = (MessageType)body[0];
        var payload = body.AsSpan(1).ToArray();
        return (type, payload);
    }

    /// <summary>Fills the buffer fully. Returns false only if zero bytes were read (clean EOF).</summary>
    private static async Task<bool> ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset), ct);
            if (read == 0)
            {
                if (offset == 0) return false;        // nothing started: clean EOF
                throw new EndOfStreamException();      // partial message: corrupt
            }
            offset += read;
        }
        return true;
    }
}
