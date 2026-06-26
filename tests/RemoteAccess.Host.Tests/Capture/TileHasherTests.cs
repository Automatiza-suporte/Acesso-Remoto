using RemoteAccess.Host.Capture;

namespace RemoteAccess.Host.Tests.Capture;

public class TileHasherTests
{
    [Fact]
    public void Identical_Bytes_Hash_Equal()
    {
        byte[] a = { 1, 2, 3, 4, 5 };
        byte[] b = { 1, 2, 3, 4, 5 };
        Assert.Equal(TileHasher.Hash(a), TileHasher.Hash(b));
    }

    [Fact]
    public void Different_Bytes_Hash_Different()
    {
        byte[] a = { 1, 2, 3, 4, 5 };
        byte[] b = { 1, 2, 3, 4, 6 };
        Assert.NotEqual(TileHasher.Hash(a), TileHasher.Hash(b));
    }

    [Fact]
    public void Empty_Is_Stable()
    {
        Assert.Equal(TileHasher.Hash(Array.Empty<byte>()), TileHasher.Hash(Array.Empty<byte>()));
    }
}
