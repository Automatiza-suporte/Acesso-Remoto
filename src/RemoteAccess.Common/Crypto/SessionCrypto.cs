using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace RemoteAccess.Common.Crypto;

/// <summary>Funções puras de derivação para a sessão E2E (ECDH+HKDF+SAS).</summary>
public static class SessionCrypto
{
    private const int KeySize = 32;

    /// <summary>Transcript canônico (ordem-independente) das duas chaves públicas.</summary>
    public static byte[] BuildTranscript(byte[] spkiA, byte[] spkiB)
    {
        var (first, second) = Compare(spkiA, spkiB) <= 0 ? (spkiA, spkiB) : (spkiB, spkiA);
        var buffer = new byte[4 + first.Length + 4 + second.Length];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteInt32BigEndian(span, first.Length);
        first.CopyTo(span.Slice(4));
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(4 + first.Length), second.Length);
        second.CopyTo(span.Slice(8 + first.Length));
        return buffer;
    }

    /// <summary>Deriva (SendKey, RecvKey) a partir do segredo ECDH bruto.</summary>
    public static (byte[] SendKey, byte[] RecvKey) DeriveKeys(
        byte[] sharedSecret, byte[] transcript, string code, bool isHost)
    {
        // salt = transcript (liga as chaves às chaves públicas trocadas).
        byte[] hostToViewer = Derive(sharedSecret, salt: transcript, label: "h2v", code, KeySize);
        byte[] viewerToHost = Derive(sharedSecret, salt: transcript, label: "v2h", code, KeySize);
        return isHost ? (hostToViewer, viewerToHost) : (viewerToHost, hostToViewer);
    }

    /// <summary>SAS de 6 dígitos ligado ao transcript + código.</summary>
    public static string ComputeSas(byte[] transcript, string code)
    {
        byte[] material = Derive(transcript, salt: Array.Empty<byte>(), label: "sas", code, outputLength: 4);
        uint value = BinaryPrimitives.ReadUInt32BigEndian(material);
        return (value % 1_000_000u).ToString("D6");
    }

    // Único helper HKDF. info = label || 0x00 || code.
    private static byte[] Derive(byte[] ikm, byte[] salt, string label, string code, int outputLength)
    {
        var labelBytes = Encoding.ASCII.GetBytes(label);
        var codeBytes = Encoding.ASCII.GetBytes(code);
        var info = new byte[labelBytes.Length + 1 + codeBytes.Length];
        labelBytes.CopyTo(info, 0);
        info[labelBytes.Length] = 0x00;
        codeBytes.CopyTo(info, labelBytes.Length + 1);

        return HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, outputLength, salt, info);
    }

    private static int Compare(byte[] a, byte[] b)
    {
        int len = Math.Min(a.Length, b.Length);
        for (int i = 0; i < len; i++)
        {
            int d = a[i].CompareTo(b[i]);
            if (d != 0) return d;
        }
        return a.Length.CompareTo(b.Length);
    }
}
