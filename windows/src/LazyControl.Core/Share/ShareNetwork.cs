using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace LazyControl.Core;

public sealed record ShareNetwork(string Address, string Name, bool HasGateway)
{
    private const string SelfGivenStart = "169.254.";

    private bool IsSelfGiven => Address.StartsWith(SelfGivenStart, StringComparison.Ordinal);

    public static bool IsPrivate(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes() switch
    {
        [10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..] or [169, 254, ..] => true,
        _ => false
    };

    public static IReadOnlyList<ShareNetwork> Ordered(IEnumerable<ShareNetwork> networks) =>
        networks.OrderBy(network => network.IsSelfGiven).ThenByDescending(network => network.HasGateway).DistinctBy(network => network.Address).ToList();

    public static IReadOnlyList<ShareNetwork> Now()
    {
        try
        {
            return Ordered(NetworkInterface.GetAllNetworkInterfaces()
                .Where(network => network.OperationalStatus == OperationalStatus.Up && network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(NetworksOf));
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    private static IReadOnlyList<ShareNetwork> NetworksOf(NetworkInterface network)
    {
        try
        {
            var properties = network.GetIPProperties();
            var hasGateway = properties.GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork && !gateway.Address.Equals(IPAddress.Any));
            return properties.UnicastAddresses.Where(unicast => IsPrivate(unicast.Address))
                .Select(unicast => new ShareNetwork(unicast.Address.ToString(), network.Name, hasGateway)).ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
