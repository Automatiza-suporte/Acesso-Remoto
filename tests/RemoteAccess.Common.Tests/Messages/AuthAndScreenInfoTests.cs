using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests.Messages;

public class AuthAndScreenInfoTests
{
    [Fact]
    public void AuthRequest_RoundTrips()
    {
        var msg = new AuthRequestMessage("hunter2");
        var back = AuthRequestMessage.Deserialize(msg.Serialize());
        Assert.Equal("hunter2", back.Password);
        Assert.Equal(MessageType.AuthRequest, msg.Type);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AuthResult_RoundTrips(bool ok)
    {
        var msg = new AuthResultMessage(ok);
        var back = AuthResultMessage.Deserialize(msg.Serialize());
        Assert.Equal(ok, back.Ok);
        Assert.Equal(MessageType.AuthResult, msg.Type);
    }

    [Fact]
    public void ScreenInfo_RoundTrips()
    {
        var msg = new ScreenInfoMessage(1920, 1080);
        var back = ScreenInfoMessage.Deserialize(msg.Serialize());
        Assert.Equal(1920, back.Width);
        Assert.Equal(1080, back.Height);
        Assert.Equal(MessageType.ScreenInfo, msg.Type);
    }
}
