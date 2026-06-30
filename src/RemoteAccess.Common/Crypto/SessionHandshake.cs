using System.Buffers.Binary;
using System.Security.Cryptography;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Crypto;

public sealed record HandshakeResult(byte[] SendKey, byte[] RecvKey, string Sas);

/// <summary>
/// Handshake commit-reveal sobre ECDH P-256. O commit impede que um relay
/// malicioso "ajuste" chaves para forjar um SAS coincidente (anti-MITM).
/// </summary>
public static class SessionHandshake
{
    private const int NonceLen = 16;

    public static async Task<HandshakeResult> PerformAsync(
        IFrameTransport transport, bool isHost, string code, CancellationToken ct)
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] mySpki = ecdh.PublicKey.ExportSubjectPublicKeyInfo();
        byte[] myNonce = RandomNumberGenerator.GetBytes(NonceLen);
        byte[] myCommit = SHA256.HashData(Concat(mySpki, myNonce));

        // 1) Troca de commits.
        await transport.SendAsync(myCommit, ct);
        byte[] peerCommit = await ReceiveAsync(transport, ct);

        // 2) Troca de reveals.
        await transport.SendAsync(EncodeReveal(mySpki, myNonce), ct);
        byte[] peerReveal = await ReceiveAsync(transport, ct);
        var (peerSpki, peerNonce) = DecodeReveal(peerReveal);

        // 3) Verifica o commit do par.
        byte[] expected = SHA256.HashData(Concat(peerSpki, peerNonce));
        if (!CryptographicOperations.FixedTimeEquals(expected, peerCommit))
            throw new CryptographicException("Commit do par não confere (possível MITM).");

        // 4) Deriva segredo ECDH bruto.
        using var peerKey = ECDiffieHellman.Create();
        peerKey.ImportSubjectPublicKeyInfo(peerSpki, out _);
        byte[] shared = ecdh.DeriveRawSecretAgreement(peerKey.PublicKey);

        // 5) Deriva chaves direcionais + SAS.
        byte[] transcript = SessionCrypto.BuildTranscript(mySpki, peerSpki);
        var (sendKey, recvKey) = SessionCrypto.DeriveKeys(shared, transcript, code, isHost);
        string sas = SessionCrypto.ComputeSas(transcript, code);
        return new HandshakeResult(sendKey, recvKey, sas);
    }

    private static async Task<byte[]> ReceiveAsync(IFrameTransport transport, CancellationToken ct)
    {
        var frame = await transport.ReceiveAsync(ct);
        if (frame is null)
            throw new CryptographicException("Conexão fechada durante o handshake.");
        return frame;
    }

    private static byte[] EncodeReveal(byte[] spki, byte[] nonce)
    {
        var buffer = new byte[2 + spki.Length + NonceLen];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, (ushort)spki.Length);
        spki.CopyTo(buffer, 2);
        nonce.CopyTo(buffer, 2 + spki.Length);
        return buffer;
    }

    private static (byte[] Spki, byte[] Nonce) DecodeReveal(byte[] frame)
    {
        if (frame.Length < 2 + NonceLen)
            throw new CryptographicException("Reveal muito curto.");
        int spkiLen = BinaryPrimitives.ReadUInt16BigEndian(frame);
        if (frame.Length != 2 + spkiLen + NonceLen)
            throw new CryptographicException("Reveal malformado.");
        var spki = frame[2..(2 + spkiLen)];
        var nonce = frame[(2 + spkiLen)..];
        return (spki, nonce);
    }

    private static byte[] Concat(byte[] a, byte[] b)
    {
        var result = new byte[a.Length + b.Length];
        a.CopyTo(result, 0);
        b.CopyTo(result, a.Length);
        return result;
    }
}
