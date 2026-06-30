using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Tests.Relay;

public class PairingProtocolTests
{
    [Fact]
    public void Register_RoundTrips()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodeRegister());
        Assert.Equal(PairingOp.Register, op);
        Assert.Equal("", text);
    }

    [Fact]
    public void Registered_CarriesCode()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodeRegistered("482915"));
        Assert.Equal(PairingOp.Registered, op);
        Assert.Equal("482915", text);
    }

    [Fact]
    public void Join_CarriesCode()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodeJoin("482915"));
        Assert.Equal(PairingOp.Join, op);
        Assert.Equal("482915", text);
    }

    [Fact]
    public void Paired_RoundTrips()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodePaired());
        Assert.Equal(PairingOp.Paired, op);
        Assert.Equal("", text);
    }

    [Fact]
    public void Error_CarriesReason()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodeError("NoSuchSession"));
        Assert.Equal(PairingOp.Error, op);
        Assert.Equal("NoSuchSession", text);
    }

    [Fact]
    public void Decode_Empty_Throws()
    {
        Assert.Throws<FormatException>(() => PairingProtocol.Decode(Array.Empty<byte>()));
    }
}
