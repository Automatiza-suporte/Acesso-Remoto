using System.Security.Cryptography;
using System.Text;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Net;

/// <summary>Password handshake. Server side here; client side added in Plan 3 (Viewer).</summary>
public static class AuthHandshake
{
    /// <summary>
    /// Reads the first message; if it is an AuthRequest with the expected password,
    /// replies AuthResult(true) and returns true. Otherwise replies AuthResult(false) and returns false.
    /// </summary>
    public static async Task<bool> AuthenticateAsync(
        MessageChannel channel, string expectedPassword, CancellationToken ct = default)
    {
        IMessage? first = await channel.ReceiveAsync(ct);
        if (first is null)
            return false; // peer closed before authenticating — nothing to reply to
        bool ok = first is AuthRequestMessage auth && FixedTimeEquals(auth.Password, expectedPassword);
        await channel.SendAsync(new AuthResultMessage(ok), ct);
        return ok;
    }

    /// <summary>
    /// Client side: sends the password and returns true if the server replies AuthResult(true).
    /// </summary>
    public static async Task<bool> AuthenticateClientAsync(
        MessageChannel channel, string password, CancellationToken ct = default)
    {
        await channel.SendAsync(new AuthRequestMessage(password), ct);
        var reply = await channel.ReceiveAsync(ct);
        return reply is AuthResultMessage result && result.Ok;
    }

    private static bool FixedTimeEquals(string a, string b)
    {
        byte[] ba = Encoding.UTF8.GetBytes(a);
        byte[] bb = Encoding.UTF8.GetBytes(b);
        return CryptographicOperations.FixedTimeEquals(ba, bb);
    }
}
