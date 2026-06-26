using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class PayloadIoTests
{
    [Fact]
    public void ReadBytes_Throws_When_Length_Prefix_Exceeds_Available()
    {
        // little-endian int 10 followed by only 3 bytes
        byte[] bytes = { 10, 0, 0, 0, 1, 2, 3 };
        Assert.Throws<EndOfStreamException>(() => PayloadIo.Read<byte[]>(bytes, r => r.ReadBytes()));
    }

    [Fact]
    public void Read_Throws_On_Trailing_Unconsumed_Bytes()
    {
        // reads one int (4 bytes), leaving 1 unconsumed byte
        byte[] bytes = { 1, 0, 0, 0, 99 };
        Assert.Throws<InvalidDataException>(() => PayloadIo.Read<int>(bytes, r => r.ReadInt32()));
    }

    [Fact]
    public void ReadBytes_Throws_On_Negative_Length_Prefix()
    {
        // little-endian -1 = { 0xFF, 0xFF, 0xFF, 0xFF }
        byte[] bytes = { 0xFF, 0xFF, 0xFF, 0xFF };
        Assert.Throws<InvalidDataException>(() => PayloadIo.Read<byte[]>(bytes, r => r.ReadBytes()));
    }
}
