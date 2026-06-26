using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Files;

/// <summary>Reads a file and produces the protocol messages to transfer it.</summary>
public sealed class FileSender
{
    private readonly int _chunkSize;
    public FileSender(int chunkSize = 64 * 1024) => _chunkSize = chunkSize;

    public IEnumerable<IMessage> BuildMessages(string filePath)
    {
        byte[] content = File.ReadAllBytes(filePath);
        yield return new FileOfferMessage(Path.GetFileName(filePath), content.Length);

        int seq = 0;
        for (int offset = 0; offset < content.Length; offset += _chunkSize)
        {
            int size = Math.Min(_chunkSize, content.Length - offset);
            var chunk = new byte[size];
            Array.Copy(content, offset, chunk, 0, size);
            yield return new FileChunkMessage(seq++, chunk);
        }

        yield return new FileEndMessage(Hashing.Sha256Hex(content));
    }
}
