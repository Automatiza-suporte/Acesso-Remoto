using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class ProtocolTests
{
    [Fact]
    public async Task Encode_Then_Read_RoundTrips_Type_And_Payload()
    {
        byte[] payload = { 0xDE, 0xAD, 0xBE, 0xEF };
        byte[] frame = Protocol.Encode(MessageType.ClipboardUpdate, payload);

        using var stream = new MemoryStream(frame);
        var result = await Protocol.ReadAsync(stream);

        Assert.NotNull(result);
        Assert.Equal(MessageType.ClipboardUpdate, result!.Value.Type);
        Assert.Equal(payload, result.Value.Payload);
    }

    [Fact]
    public async Task Read_Returns_Null_On_Clean_Eof()
    {
        using var stream = new MemoryStream(Array.Empty<byte>());
        var result = await Protocol.ReadAsync(stream);
        Assert.Null(result);
    }

    [Fact]
    public async Task Read_Handles_Two_Messages_In_Sequence()
    {
        using var stream = new MemoryStream();
        stream.Write(Protocol.Encode(MessageType.Heartbeat, Array.Empty<byte>()));
        stream.Write(Protocol.Encode(MessageType.Disconnect, new byte[] { 1 }));
        stream.Position = 0;

        var first = await Protocol.ReadAsync(stream);
        var second = await Protocol.ReadAsync(stream);

        Assert.Equal(MessageType.Heartbeat, first!.Value.Type);
        Assert.Empty(first.Value.Payload);
        Assert.Equal(MessageType.Disconnect, second!.Value.Type);
        Assert.Equal(new byte[] { 1 }, second.Value.Payload);
    }

    [Fact]
    public async Task Read_Throws_On_Truncated_Body()
    {
        // length says 5 bytes follow, but only 2 are present
        byte[] truncated = { 0, 0, 0, 5, (byte)MessageType.Heartbeat, 0x01 };
        using var stream = new MemoryStream(truncated);
        await Assert.ThrowsAsync<EndOfStreamException>(() => Protocol.ReadAsync(stream));
    }
}
