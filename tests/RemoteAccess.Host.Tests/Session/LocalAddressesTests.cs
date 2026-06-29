using System.Net;
using RemoteAccess.Host.Session;

namespace RemoteAccess.Host.Tests.Session;

public class LocalAddressesTests
{
    [Fact]
    public void FilterDisplayable_Keeps_Ipv4_Drops_Loopback()
    {
        var input = new[]
        {
            IPAddress.Parse("127.0.0.1"),
            IPAddress.Parse("10.8.0.3"),     // typical VPN
            IPAddress.Parse("192.168.1.5"),
            IPAddress.IPv6Loopback,
        };

        var result = LocalAddresses.FilterDisplayable(input);

        Assert.Equal(new[] { "10.8.0.3", "192.168.1.5" }, result);
    }

    [Fact]
    public void FilterDisplayable_Returns_Empty_When_Only_Loopback()
    {
        var result = LocalAddresses.FilterDisplayable(new[] { IPAddress.Loopback });
        Assert.Empty(result);
    }
}
