using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Integration.Tests;

public class AuthOverTcpTests
{
    [Fact]
    public async Task Correct_Password_Then_ScreenInfo_Flows_To_Client()
    {
        await using var harness = await LoopbackHarness.CreateAsync();

        // Server side: authenticate then announce screen size.
        Task serverSide = Task.Run(async () =>
        {
            bool ok = await AuthHandshake.AuthenticateAsync(harness.Server, "424242", harness.Timeout);
            Assert.True(ok);
            await harness.Server.SendAsync(new ScreenInfoMessage(1366, 768), harness.Timeout);
        });

        try
        {
            bool clientOk = await AuthHandshake.AuthenticateClientAsync(harness.Client, "424242", harness.Timeout);
            Assert.True(clientOk);

            var info = Assert.IsType<ScreenInfoMessage>(await harness.Client.ReceiveAsync(harness.Timeout));
            Assert.Equal(1366, info.Width);
            Assert.Equal(768, info.Height);
        }
        finally { await serverSide; }
    }

    [Fact]
    public async Task Wrong_Password_Is_Rejected_Over_Tcp()
    {
        await using var harness = await LoopbackHarness.CreateAsync();

        Task<bool> serverSide = AuthHandshake.AuthenticateAsync(harness.Server, "111111", harness.Timeout);
        bool clientOk = await AuthHandshake.AuthenticateClientAsync(harness.Client, "999999", harness.Timeout);

        Assert.False(clientOk);
        Assert.False(await serverSide);
    }
}
