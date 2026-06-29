namespace RemoteAccess.Host.Capture;

/// <summary>FNV-1a 64-bit hash of a byte span. Fast, non-cryptographic; for change detection only.</summary>
public static class TileHasher
{
    private const ulong Offset = 14695981039346656037;
    private const ulong Prime = 1099511628211;

    public static ulong Hash(ReadOnlySpan<byte> data)
    {
        ulong hash = Offset;
        foreach (byte b in data)
        {
            hash ^= b;
            hash *= Prime;
        }
        return hash;
    }
}
