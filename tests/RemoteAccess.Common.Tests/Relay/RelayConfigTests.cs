using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Tests.Relay;

public class RelayConfigTests
{
    [Fact]
    public void Load_Reads_RelayUrl_From_Json()
    {
        var path = Path.Combine(Path.GetTempPath(), $"relay-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """{ "relayUrl": "wss://relay.exemplo.com:443/ws" }""");
        try
        {
            var cfg = RelayConfig.Load(path);
            Assert.Equal("wss://relay.exemplo.com:443/ws", cfg.RelayUrl);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Load_Missing_File_Throws_FileNotFound()
    {
        var path = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json");
        Assert.Throws<FileNotFoundException>(() => RelayConfig.Load(path));
    }
}
