using System.Security.Cryptography;
using RemoteAccess.Common.Crypto;

namespace RemoteAccess.Common.Tests.Crypto;

public class AeadCipherTests
{
    private static byte[] Key() => RandomNumberGenerator.GetBytes(32);

    [Fact]
    public void Seal_Then_Open_RoundTrips()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);
        var plaintext = new byte[] { 10, 20, 30, 40 };

        var sealed1 = sender.Seal(plaintext);
        var opened = receiver.Open(sealed1);

        Assert.Equal(plaintext, opened);
    }

    [Fact]
    public void Open_Rejects_Replayed_Frame()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);

        var sealed1 = sender.Seal(new byte[] { 1 });
        receiver.Open(sealed1);

        Assert.Throws<CryptographicException>(() => receiver.Open(sealed1));
    }

    [Fact]
    public void Open_Rejects_Tampered_Ciphertext()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);

        var sealed1 = sender.Seal(new byte[] { 1, 2, 3 });
        sealed1[^1] ^= 0xFF; // corrompe o tag

        // AesGcm.Decrypt lança AuthenticationTagMismatchException (: CryptographicException)
        Assert.ThrowsAny<CryptographicException>(() => receiver.Open(sealed1));
    }

    [Fact]
    public void Open_Rejects_Wrong_Key()
    {
        var sender = new AeadCipher(Key());
        var receiver = new AeadCipher(Key());
        var sealed1 = sender.Seal(new byte[] { 9 });
        // AesGcm.Decrypt lança AuthenticationTagMismatchException (: CryptographicException)
        Assert.ThrowsAny<CryptographicException>(() => receiver.Open(sealed1));
    }

    [Fact]
    public void Multiple_Frames_RoundTrip_In_Order()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);

        for (int i = 0; i < 5; i++)
        {
            var msg = new byte[] { (byte)i };
            Assert.Equal(msg, receiver.Open(sender.Seal(msg)));
        }
    }

    [Fact]
    public void Open_Rejects_Out_Of_Order_Frame()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);

        var f0 = sender.Seal(new byte[] { 0 });
        var f1 = sender.Seal(new byte[] { 1 });

        receiver.Open(f1); // aceita counter 1 primeiro
        Assert.Throws<CryptographicException>(() => receiver.Open(f0)); // counter 0 < 1 → rejeita
    }
}
