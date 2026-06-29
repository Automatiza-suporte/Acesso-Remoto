using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Files;

namespace RemoteAccess.Common.Tests.Files;

public class FileTransferTests
{
    [Fact]
    public void Sender_Emits_Offer_Then_Chunks_Then_End()
    {
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });
        try
        {
            var messages = new FileSender(chunkSize: 4).BuildMessages(path).ToList();

            Assert.IsType<FileOfferMessage>(messages[0]);
            Assert.Equal(3, messages.OfType<FileChunkMessage>().Count()); // 4 + 4 + 2
            Assert.IsType<FileEndMessage>(messages[^1]);
            Assert.Equal(10, ((FileOfferMessage)messages[0]).SizeBytes);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Receiver_Reassembles_Identical_File_And_Verifies_Checksum()
    {
        byte[] content = Enumerable.Range(0, 1000).Select(i => (byte)(i % 251)).ToArray();
        string src = Path.GetTempFileName();
        File.WriteAllBytes(src, content);
        string destDir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var messages = new FileSender(chunkSize: 64).BuildMessages(src);

            var receiver = new FileReceiver(destDir);
            string? savedPath = null;
            foreach (var msg in messages)
                savedPath = receiver.Accept(msg) ?? savedPath;

            Assert.NotNull(savedPath);
            Assert.True(receiver.LastTransferVerified);
            Assert.Equal(content, File.ReadAllBytes(savedPath!));
        }
        finally { File.Delete(src); Directory.Delete(destDir, recursive: true); }
    }

    [Fact]
    public void Receiver_Flags_Corrupted_Transfer_As_Unverified()
    {
        string destDir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var receiver = new FileReceiver(destDir);
            receiver.Accept(new FileOfferMessage("x.bin", 2));
            receiver.Accept(new FileChunkMessage(0, new byte[] { 1, 2 }));
            // Wrong checksum on purpose.
            receiver.Accept(new FileEndMessage("deadbeef"));

            Assert.False(receiver.LastTransferVerified);
        }
        finally { Directory.Delete(destDir, recursive: true); }
    }

    [Fact]
    public void Receiver_Ignores_Chunk_And_End_Without_Offer()
    {
        string destDir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var receiver = new FileReceiver(destDir);
            Assert.Null(receiver.Accept(new FileChunkMessage(0, new byte[] { 1, 2 })));
            Assert.Null(receiver.Accept(new FileEndMessage("deadbeef")));
            Assert.False(receiver.LastTransferVerified);
        }
        finally { Directory.Delete(destDir, recursive: true); }
    }
}
