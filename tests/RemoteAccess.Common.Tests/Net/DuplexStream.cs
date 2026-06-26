namespace RemoteAccess.Common.Tests.Net;

/// <summary>A stream that reads from one underlying stream and writes to another.</summary>
public sealed class DuplexStream : Stream
{
    private readonly Stream _read;
    private readonly Stream _write;
    public DuplexStream(Stream read, Stream write) { _read = read; _write = write; }

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => _write.Flush();
    public override int Read(byte[] buffer, int offset, int count) => _read.Read(buffer, offset, count);
    public override void Write(byte[] buffer, int offset, int count) => _write.Write(buffer, offset, count);
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

/// <summary>A FIFO memory stream where reads block until data is available (single producer/consumer).</summary>
public sealed class BlockingMemoryStream : Stream
{
    private readonly object _lock = new();
    private readonly Queue<byte> _buffer = new();
    private readonly SemaphoreSlim _available = new(0);

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }

    public override void Write(byte[] buffer, int offset, int count)
    {
        lock (_lock)
            for (int i = 0; i < count; i++)
                _buffer.Enqueue(buffer[offset + i]);
        _available.Release(count);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = 0;
        for (; read < count; read++)
        {
            _available.Wait();
            lock (_lock)
                buffer[offset + read] = _buffer.Dequeue();
        }
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
