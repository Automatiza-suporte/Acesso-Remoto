using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests.Messages;

public class FileAndControlMessagesTests
{
    [Fact]
    public void FileOffer_RoundTrips()
    {
        var msg = new FileOfferMessage("relatorio.pdf", 1048576);
        var back = FileOfferMessage.Deserialize(msg.Serialize());
        Assert.Equal("relatorio.pdf", back.FileName);
        Assert.Equal(1048576, back.SizeBytes);
        Assert.Equal(MessageType.FileOffer, msg.Type);
    }

    [Fact]
    public void FileChunk_RoundTrips()
    {
        byte[] data = { 1, 2, 3, 4, 5 };
        var msg = new FileChunkMessage(Sequence: 7, Data: data);
        var back = FileChunkMessage.Deserialize(msg.Serialize());
        Assert.Equal(7, back.Sequence);
        Assert.Equal(data, back.Data);
        Assert.Equal(MessageType.FileChunk, msg.Type);
    }

    [Fact]
    public void FileEnd_RoundTrips()
    {
        var msg = new FileEndMessage("abc123def456");
        var back = FileEndMessage.Deserialize(msg.Serialize());
        Assert.Equal("abc123def456", back.Sha256Hex);
        Assert.Equal(MessageType.FileEnd, msg.Type);
    }

    [Fact]
    public void Heartbeat_Serializes_To_Empty_Payload()
    {
        var msg = new HeartbeatMessage();
        Assert.Empty(msg.Serialize());
        Assert.Equal(MessageType.Heartbeat, msg.Type);
    }

    [Fact]
    public void Disconnect_RoundTrips_Reason()
    {
        var msg = new DisconnectMessage("encerrado pelo cliente");
        var back = DisconnectMessage.Deserialize(msg.Serialize());
        Assert.Equal("encerrado pelo cliente", back.Reason);
        Assert.Equal(MessageType.Disconnect, msg.Type);
    }
}
