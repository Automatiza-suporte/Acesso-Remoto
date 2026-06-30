using System.Security.Cryptography;
using RemoteAccess.Common.Crypto;
using RemoteAccess.Common.Relay;
using RemoteAccess.Common.Tests.Relay;

namespace RemoteAccess.Common.Tests.Crypto;

public class SessionHandshakeTests
{
    [Fact]
    public async Task Both_Sides_Derive_Mirrored_Keys_And_Same_Sas()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();

        var hostTask = SessionHandshake.PerformAsync(hostT, isHost: true, "424242", CancellationToken.None);
        var viewerTask = SessionHandshake.PerformAsync(viewerT, isHost: false, "424242", CancellationToken.None);

        var host = await hostTask;
        var viewer = await viewerTask;

        Assert.Equal(host.Sas, viewer.Sas);
        Assert.Equal(host.SendKey, viewer.RecvKey);
        Assert.Equal(host.RecvKey, viewer.SendKey);
    }

    [Fact]
    public async Task Derived_Keys_Encrypt_End_To_End()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var hostTask = SessionHandshake.PerformAsync(hostT, true, "424242", CancellationToken.None);
        var viewerTask = SessionHandshake.PerformAsync(viewerT, false, "424242", CancellationToken.None);
        var host = await hostTask;
        var viewer = await viewerTask;

        var hostSender = new AeadCipher(host.SendKey);
        var viewerReceiver = new AeadCipher(viewer.RecvKey);
        var msg = new byte[] { 42, 43, 44 };
        Assert.Equal(msg, viewerReceiver.Open(hostSender.Seal(msg)));
    }

    [Fact]
    public async Task Throws_When_Peer_Reveal_Does_Not_Match_Commit()
    {
        var (hostT, peerT) = InMemoryFrameTransport.CreatePair();
        var hostTask = SessionHandshake.PerformAsync(hostT, true, "424242", CancellationToken.None);

        // Peer malicioso: envia um commit válido, mas um reveal que NÃO corresponde a ele.
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] spki = ecdh.PublicKey.ExportSubjectPublicKeyInfo();
        byte[] realNonce = RandomNumberGenerator.GetBytes(16);
        byte[] commit = SHA256.HashData(Concat(spki, realNonce));

        await peerT.ReceiveAsync();          // consome o commit do host
        await peerT.SendAsync(commit);       // envia nosso commit
        await peerT.ReceiveAsync();          // consome o reveal do host
        byte[] badNonce = RandomNumberGenerator.GetBytes(16); // != realNonce
        await peerT.SendAsync(EncodeReveal(spki, badNonce));  // reveal que não bate com o commit

        await Assert.ThrowsAsync<CryptographicException>(() => hostTask);

        static byte[] Concat(byte[] a, byte[] b)
        {
            var r = new byte[a.Length + b.Length];
            a.CopyTo(r, 0);
            b.CopyTo(r, a.Length);
            return r;
        }

        static byte[] EncodeReveal(byte[] spki, byte[] nonce)
        {
            var buf = new byte[2 + spki.Length + 16];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(buf, (ushort)spki.Length);
            spki.CopyTo(buf, 2);
            nonce.CopyTo(buf, 2 + spki.Length);
            return buf;
        }
    }
}
