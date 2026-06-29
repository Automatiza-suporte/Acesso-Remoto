using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Files;

/// <summary>Consumes file-transfer messages and writes the result to a destination directory.</summary>
public sealed class FileReceiver
{
    private readonly string _destinationDir;
    private string? _fileName;
    private readonly MemoryStream _buffer = new();
    private bool _receiving;

    public FileReceiver(string destinationDir) => _destinationDir = destinationDir;

    /// <summary>True if the most recently completed transfer matched its checksum.</summary>
    public bool LastTransferVerified { get; private set; }

    /// <summary>
    /// Feeds one message in. Returns the saved file path when a transfer completes
    /// (on FileEnd), otherwise null.
    /// </summary>
    public string? Accept(IMessage message)
    {
        switch (message)
        {
            case FileOfferMessage offer:
                _receiving = true;
                _fileName = SanitizeName(offer.FileName);
                _buffer.SetLength(0);
                return null;

            case FileChunkMessage chunk:
                if (!_receiving) return null;
                _buffer.Write(chunk.Data, 0, chunk.Data.Length);
                return null;

            case FileEndMessage end:
                if (!_receiving) return null;
                return Complete(end.Sha256Hex);

            default:
                return null;
        }
    }

    private string? Complete(string expectedHash)
    {
        _receiving = false;
        byte[] buffer = _buffer.GetBuffer();
        int length = (int)_buffer.Length;
        LastTransferVerified = string.Equals(
            Hashing.Sha256Hex(buffer.AsSpan(0, length)), expectedHash, StringComparison.OrdinalIgnoreCase);

        if (!LastTransferVerified)
            return null;

        Directory.CreateDirectory(_destinationDir);
        string path = Path.Combine(_destinationDir, _fileName ?? "received.bin");
        using (var fs = File.Create(path))
        {
            _buffer.Position = 0;
            _buffer.CopyTo(fs);
        }
        return path;
    }

    private static string SanitizeName(string name)
    {
        // Strip any path components and invalid chars to avoid path traversal.
        string baseName = Path.GetFileName(name);
        foreach (char c in Path.GetInvalidFileNameChars())
            baseName = baseName.Replace(c, '_');
        return string.IsNullOrWhiteSpace(baseName) ? "received.bin" : baseName;
    }
}
