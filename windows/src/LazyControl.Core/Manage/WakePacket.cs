using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace LazyControl.Core;

public delegate Task SendDatagram(IPAddress from, IPEndPoint to, ReadOnlyMemory<byte> packet, CancellationToken stop);

public static class WakePacket
{
    private const int Copies = 16;
    private static readonly byte[] Start = [0xff, 0xff, 0xff, 0xff, 0xff, 0xff];

    public static byte[] For(string address)
    {
        if (!WakeAddress.IsValid(address)) throw new ArgumentException("The hardware address is not valid.", nameof(address));
        return [.. Start, .. Enumerable.Repeat(Convert.FromHexString(address), Copies).SelectMany(copy => copy)];
    }
}

public sealed record WakeNetwork(IPAddress Local, int PrefixLength)
{
    private const int LongestPrefix = 30;

    public IPAddress? Broadcast
    {
        get
        {
            if (Local.AddressFamily != AddressFamily.InterNetwork || PrefixLength is < 1 or > LongestPrefix) return null;
            var bytes = Local.GetAddressBytes();
            BinaryPrimitives.WriteUInt32BigEndian(bytes, BinaryPrimitives.ReadUInt32BigEndian(bytes) | uint.MaxValue >> PrefixLength);
            return new(bytes);
        }
    }
}

public sealed class WakeSender(Func<IReadOnlyList<WakeNetwork>> networks, SendDatagram send, TimeProvider clock)
{
    private const int Port = 9;
    private const int Rounds = 3;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    public async Task SendAsync(IReadOnlyList<string> addresses, CancellationToken stop)
    {
        var packets = addresses.Select(WakePacket.For).ToList();
        for (var round = 0; round < Rounds; round++)
        {
            if (round > 0) await Task.Delay(Interval, clock, stop).ConfigureAwait(false);
            var current = networks();
            foreach (var packet in packets)
                foreach (var network in current)
                    await SendAsync(network, packet, stop).ConfigureAwait(false);
        }
    }

    private async Task SendAsync(WakeNetwork network, byte[] packet, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        if (network.Broadcast is not { } broadcast) return;
        try
        {
            await send(network.Local, new(broadcast, Port), packet, stop).ConfigureAwait(false);
        }
        catch (SocketException)
        {
        }
    }
}

public static class WakeUdp
{
    public static IReadOnlyList<WakeNetwork> Networks()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(network => network.OperationalStatus == OperationalStatus.Up
                    && network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(NetworksOf).ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    public static async Task SendAsync(IPAddress from, IPEndPoint to, ReadOnlyMemory<byte> packet, CancellationToken stop)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
        socket.Bind(new IPEndPoint(from, 0));
        await socket.SendToAsync(packet, to, stop).ConfigureAwait(false);
    }

    private static IReadOnlyList<WakeNetwork> NetworksOf(NetworkInterface network)
    {
        try
        {
            return network.GetIPProperties().UnicastAddresses
                .Where(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(unicast => new WakeNetwork(unicast.Address, unicast.PrefixLength)).ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
