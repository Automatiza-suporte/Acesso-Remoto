using RemoteAccess.Common.Files;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Integration.Tests;

public class FileTransferOverTcpTests
{
    [Fact]
    public async Task File_Sent_Over_Tcp_Is_Reassembled_Intact()
    {
        byte[] content = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7 % 256)).ToArray();
        string src = Path.GetTempFileName();
        File.WriteAllBytes(src, content);
        string destDir = Directory.CreateTempSubdirectory().FullName;

        await using var harness = await LoopbackHarness.CreateAsync();
        try
        {
            // Sender pushes all file messages through the socket.
            Task sender = Task.Run(async () =>
            {
                foreach (var msg in new FileSender(chunkSize: 512).BuildMessages(src))
                    await harness.Client.SendAsync(msg, harness.Timeout);
            });

            try
            {
                // Receiver consumes until FileEnd yields a saved path.
                var receiver = new FileReceiver(destDir);
                string? savedPath = null;
                while (savedPath is null)
                {
                    var msg = await harness.Server.ReceiveAsync(harness.Timeout);
                    Assert.NotNull(msg);
                    savedPath = receiver.Accept(msg!);
                }

                Assert.True(receiver.LastTransferVerified);
                Assert.Equal(content, File.ReadAllBytes(savedPath!));
            }
            finally { try { await sender; } catch { } }
        }
        finally
        {
            File.Delete(src);
            Directory.Delete(destDir, recursive: true);
        }
    }
}
