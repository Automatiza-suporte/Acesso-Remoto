using System.Security.Cryptography;

namespace RemoteAccess.Common;

public static class Hashing
{
    /// <summary>Lower-case hex SHA-256 of the given bytes.</summary>
    public static string Sha256Hex(ReadOnlySpan<byte> data)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(data, hash);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
