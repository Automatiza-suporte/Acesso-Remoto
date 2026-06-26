using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RemoteAccess.Host.Session;

/// <summary>Lists local IPv4 addresses for display so the client can read the VPN IP.</summary>
public static class LocalAddresses
{
    /// <summary>Keeps non-loopback IPv4 addresses, formatted as strings, in input order.</summary>
    public static IReadOnlyList<string> FilterDisplayable(IEnumerable<IPAddress> addresses)
    {
        var result = new List<string>();
        foreach (var addr in addresses)
        {
            if (addr.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(addr))
                result.Add(addr.ToString());
        }
        return result;
    }

    /// <summary>Reads the machine's current IPv4 addresses from active interfaces.</summary>
    public static IReadOnlyList<string> GetDisplayable()
    {
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni => ni.OperationalStatus == OperationalStatus.Up)
            .SelectMany(ni => ni.GetIPProperties().UnicastAddresses)
            .Select(ua => ua.Address);
        return FilterDisplayable(addresses);
    }
}
