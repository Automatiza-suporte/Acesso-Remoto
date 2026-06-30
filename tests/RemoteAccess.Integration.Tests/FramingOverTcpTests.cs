using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Integration.Tests;

public class FramingOverTcpTests
{
    [Fact]
    public async Task Many_Interleaved_Messages_Arrive_Intact_And_In_Order()
    {
        await using var harness = await LoopbackHarness.CreateAsync();

        var sent = new List<IMessage>();
        for (int i = 0; i < 100; i++)
        {
            sent.Add(new FrameTileMessage(new PixelRect(i, 0, 16, 16), new byte[] { (byte)i, 0xFF }));
            sent.Add(new MouseInputMessage(i, i * 2, MouseButtons.Left, 0));
            sent.Add(new HeartbeatMessage());
        }

        Task sender = Task.Run(async () =>
        {
            foreach (var msg in sent)
                await harness.Server.SendAsync(msg, harness.Timeout);
        });

        try
        {
            for (int i = 0; i < sent.Count; i++)
            {
                var received = await harness.Client.ReceiveAsync(harness.Timeout);
                Assert.NotNull(received);
                Assert.Equal(sent[i].Type, received!.Type);

                if (sent[i] is FrameTileMessage ft)
                {
                    var rt = Assert.IsType<FrameTileMessage>(received);
                    Assert.Equal(ft.Region, rt.Region);
                    Assert.Equal(ft.JpegBytes, rt.JpegBytes);
                }
                else if (sent[i] is MouseInputMessage mi)
                {
                    var rm = Assert.IsType<MouseInputMessage>(received);
                    Assert.Equal(mi.X, rm.X);
                    Assert.Equal(mi.Y, rm.Y);
                }
            }
        }
        finally { await sender; }
    }

    [Fact]
    public async Task FrameTile_Bytes_Survive_The_Socket()
    {
        await using var harness = await LoopbackHarness.CreateAsync();
        var original = new FrameTileMessage(new PixelRect(256, 128, 64, 64),
            Enumerable.Range(0, 4096).Select(i => (byte)(i % 256)).ToArray());

        await harness.Server.SendAsync(original, harness.Timeout);
        var received = Assert.IsType<FrameTileMessage>(await harness.Client.ReceiveAsync(harness.Timeout));

        Assert.Equal(original.Region, received.Region);
        Assert.Equal(original.JpegBytes, received.JpegBytes);
    }
}
