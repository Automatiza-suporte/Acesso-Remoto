using System.Security.Cryptography;

namespace RemoteAccess.Host.Session;

/// <summary>Generates a fresh random numeric session password.</summary>
public static class SessionPassword
{
    public static string Generate(int length = 6)
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length));

        var chars = new char[length];
        for (int i = 0; i < length; i++)
            chars[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
        return new string(chars);
    }
}
