using System.Text;
using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class HashingTests
{
    [Fact]
    public void Sha256Hex_Of_Empty_Input_Matches_Known_Vector()
    {
        Assert.Equal(
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            Hashing.Sha256Hex(Array.Empty<byte>()));
    }

    [Fact]
    public void Sha256Hex_Of_Abc_Matches_Known_Vector()
    {
        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            Hashing.Sha256Hex(Encoding.ASCII.GetBytes("abc")));
    }
}
