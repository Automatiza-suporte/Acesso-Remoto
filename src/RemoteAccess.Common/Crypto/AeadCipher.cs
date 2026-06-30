using System.Buffers.Binary;
using System.Security.Cryptography;

namespace RemoteAccess.Common.Crypto;

/// <summary>
/// AES-256-GCM com nonce de contador monotônico. Frame selado:
/// [12 bytes nonce][ciphertext][16 bytes tag]. O lado receptor exige nonce
/// estritamente crescente (rejeita replay/reordenação).
/// </summary>
public sealed class AeadCipher : IDisposable
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly AesGcm _gcm;
    private ulong _sendCounter;
    private ulong _lastRecvCounter; // 0 = nenhum frame aceito ainda
    private bool _anyReceived;

    public AeadCipher(byte[] key)
    {
        if (key.Length != 32)
            throw new ArgumentException("A chave deve ter 32 bytes (AES-256).", nameof(key));
        _gcm = new AesGcm(key, TagSize);
    }

    public byte[] Seal(ReadOnlySpan<byte> plaintext)
    {
        if (_sendCounter == ulong.MaxValue)
            throw new InvalidOperationException("Contador de nonce esgotado.");
        ulong counter = _sendCounter++;
        var frame = new byte[NonceSize + plaintext.Length + TagSize];
        var nonce = frame.AsSpan(0, NonceSize);
        WriteNonce(nonce, counter);

        var ciphertext = frame.AsSpan(NonceSize, plaintext.Length);
        var tag = frame.AsSpan(NonceSize + plaintext.Length, TagSize);
        _gcm.Encrypt(nonce, plaintext, ciphertext, tag);
        return frame;
    }

    public byte[] Open(ReadOnlySpan<byte> sealedFrame)
    {
        if (sealedFrame.Length < NonceSize + TagSize)
            throw new CryptographicException("Frame selado muito curto.");

        var nonce = sealedFrame.Slice(0, NonceSize);
        ulong counter = ReadNonce(nonce);
        if (_anyReceived && counter <= _lastRecvCounter)
            throw new CryptographicException("Nonce repetido ou fora de ordem (replay).");

        int ctLen = sealedFrame.Length - NonceSize - TagSize;
        var ciphertext = sealedFrame.Slice(NonceSize, ctLen);
        var tag = sealedFrame.Slice(NonceSize + ctLen, TagSize);

        var plaintext = new byte[ctLen];
        _gcm.Decrypt(nonce, ciphertext, tag, plaintext); // lança CryptographicException se inválido

        _lastRecvCounter = counter;
        _anyReceived = true;
        return plaintext;
    }

    private static void WriteNonce(Span<byte> nonce, ulong counter)
    {
        nonce[..4].Clear();
        BinaryPrimitives.WriteUInt64BigEndian(nonce.Slice(4, 8), counter);
    }

    private static ulong ReadNonce(ReadOnlySpan<byte> nonce) =>
        BinaryPrimitives.ReadUInt64BigEndian(nonce.Slice(4, 8));

    public void Dispose() => _gcm.Dispose();
}
