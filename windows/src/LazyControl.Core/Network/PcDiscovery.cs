using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace LazyControl.Core;

public sealed record NearbyPc(string Id, string Name, string Host, int Port, DeviceKind Kind = DeviceKind.Pc);

public sealed record Announcement(string App, int Version, string Id, string Name, int Port, DeviceKind Kind = DeviceKind.Pc)
{
    private const string AppName = "lazy-control";
    private const int IdLength = 64;
    private const int MaxSize = 512;

    public static Announcement For(string id, string name, int port) => new(AppName, PcHello.CurrentVersion, id, name, port);

    public static NearbyPc? Read(ReadOnlySpan<byte> datagram, IPAddress sender)
    {
        if (datagram.Length > MaxSize) return null;
        try
        {
            var read = PcJson.Read<Announcement>(datagram);
            var isValid = read is { App: AppName, Version: >= PcHello.OldestVersion, Id.Length: IdLength, Name: not null,
                Port: > 0 and <= ushort.MaxValue } && read.Id.All(char.IsAsciiHexDigitLower);
            return isValid ? new(read.Id, RemoteDevice.FromReportedName(read.Id, read.Name!).Name, sender.ToString(), read.Port, read.Kind) : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}

public sealed class NearbyList(string ownId, Func<long> clock)
{
    private const long LifetimeMs = 10_000;
    private const int MaxEntries = 64;
    private readonly Dictionary<string, (NearbyPc Pc, long Heard)> _heard = [];

    public IReadOnlyList<NearbyPc> All
    {
        get
        {
            lock (_heard) return _heard.Values.Select(heard => heard.Pc).OrderBy(pc => pc.Name, StringComparer.CurrentCulture).ToList();
        }
    }

    public NearbyPc? For(string id)
    {
        lock (_heard) return _heard.TryGetValue(id, out var heard) ? heard.Pc : null;
    }

    public bool Hear(NearbyPc pc)
    {
        lock (_heard)
        {
            var isKnown = _heard.TryGetValue(pc.Id, out var heard);
            if (pc.Id == ownId || (!isKnown && _heard.Count >= MaxEntries)) return false;
            _heard[pc.Id] = (pc, clock());
            return !isKnown || heard.Pc != pc;
        }
    }

    public bool Expire()
    {
        lock (_heard)
        {
            var now = clock();
            var old = _heard.Values.Where(heard => now - heard.Heard > LifetimeMs).Select(heard => heard.Pc.Id).ToList();
            foreach (var id in old) _heard.Remove(id);
            return old.Count > 0;
        }
    }
}

public sealed class PcDiscovery : IDisposable
{
    public const int Port = 48610;
    private const int IntervalMs = 3000;
    private static readonly IPAddress Group = IPAddress.Parse("239.255.76.67");
    private readonly byte[] _announcement;
    private readonly CancellationTokenSource _stop = new();
    private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly HashSet<IPAddress> _joined = [];

    public PcDiscovery(string id, string name, int port)
    {
        _announcement = PcJson.Write(Announcement.For(id, name, port));
        Nearby = new(id, () => Environment.TickCount64);
        try
        {
            _socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _socket.Bind(new IPEndPoint(IPAddress.Any, Port));
        }
        catch
        {
            _socket.Dispose();
            throw;
        }
    }

    public NearbyList Nearby { get; }
    public event Action? Changed;

    public void Start()
    {
        _ = AnnounceAsync();
        _ = ListenAsync();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _socket.Dispose();
    }

    private async Task AnnounceAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var addresses = LocalAddresses();
            _joined.IntersectWith(addresses);
            foreach (var address in addresses)
            {
                try
                {
                    Join(address);
                    _socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, address.GetAddressBytes());
                    await _socket.SendToAsync(_announcement, new IPEndPoint(Group, Port), _stop.Token).ConfigureAwait(false);
                }
                catch (SocketException)
                {
                    continue;
                }
                catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
                {
                    return;
                }
            }
            if (Nearby.Expire()) Changed?.Invoke();
            await Task.Delay(IntervalMs, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private void Join(IPAddress address)
    {
        if (_joined.Contains(address)) return;
        try
        {
            _socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(Group, address));
            _joined.Add(address);
        }
        catch (SocketException)
        {
            return;
        }
    }

    private async Task ListenAsync()
    {
        var buffer = new byte[ushort.MaxValue];
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var received = await _socket.ReceiveFromAsync(buffer, new IPEndPoint(IPAddress.Any, 0), _stop.Token).ConfigureAwait(false);
                var sender = ((IPEndPoint)received.RemoteEndPoint).Address;
                if (Announcement.Read(buffer.AsSpan(0, received.ReceivedBytes), sender) is { } pc && Nearby.Hear(pc)) Changed?.Invoke();
            }
            catch (SocketException)
            {
                await Task.Delay(IntervalMs, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private static List<IPAddress> LocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(network => network.OperationalStatus == OperationalStatus.Up && network.SupportsMulticast
                    && network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(network => network.GetIPProperties().UnicastAddresses)
                .Select(unicast => unicast.Address)
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork).ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
