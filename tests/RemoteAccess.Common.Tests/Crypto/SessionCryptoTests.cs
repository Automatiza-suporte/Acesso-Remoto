using System.Security.Cryptography;
using RemoteAccess.Common.Crypto;

namespace RemoteAccess.Common.Tests.Crypto;

public class SessionCryptoTests
{
    [Fact]
    public void Transcript_Is_Order_Independent()
    {
        var a = new byte[] { 1, 2, 3 };
        var b = new byte[] { 9, 8 };
        Assert.Equal(SessionCrypto.BuildTranscript(a, b), SessionCrypto.BuildTranscript(b, a));
    }

    [Fact]
    public void Transcript_Differs_For_Different_Keys()
    {
        var t1 = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });
        var t2 = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 3 });
        Assert.NotEqual(t1, t2);
    }

    [Fact]
    public void DeriveKeys_Host_And_Viewer_Mirror()
    {
        var shared = RandomNumberGenerator.GetBytes(32);
        var transcript = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });

        var (hostSend, hostRecv) = SessionCrypto.DeriveKeys(shared, transcript, "123456", isHost: true);
        var (viewSend, viewRecv) = SessionCrypto.DeriveKeys(shared, transcript, "123456", isHost: false);

        Assert.Equal(hostSend, viewRecv);
        Assert.Equal(hostRecv, viewSend);
        Assert.NotEqual(hostSend, hostRecv);
    }

    [Fact]
    public void DeriveKeys_Differs_With_Different_Code()
    {
        var shared = RandomNumberGenerator.GetBytes(32);
        var transcript = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });
        var (a, _) = SessionCrypto.DeriveKeys(shared, transcript, "111111", isHost: true);
        var (b, _) = SessionCrypto.DeriveKeys(shared, transcript, "222222", isHost: true);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Sas_Is_Six_Digits_And_Deterministic()
    {
        var transcript = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });
        var sas1 = SessionCrypto.ComputeSas(transcript, "123456");
        var sas2 = SessionCrypto.ComputeSas(transcript, "123456");
        Assert.Equal(sas1, sas2);
        Assert.Equal(6, sas1.Length);
        Assert.All(sas1, c => Assert.True(char.IsDigit(c)));
    }

    [Fact]
    public void Sas_Differs_For_Different_Transcript()
    {
        var t1 = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });
        var t2 = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 9 });
        Assert.NotEqual(SessionCrypto.ComputeSas(t1, "123456"), SessionCrypto.ComputeSas(t2, "123456"));
    }
}
