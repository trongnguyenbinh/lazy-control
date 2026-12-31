using System.Net;
using System.Net.Sockets;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class WakePacketTests
{
    private const string Address = "0a1b2c3d4e5f";
    private static readonly WakeNetwork Home = new(IPAddress.Parse("192.168.1.20"), 24);
    private static readonly WakeNetwork Office = new(IPAddress.Parse("10.20.30.40"), 20);

    private readonly ManualClock _clock = new();
    private readonly List<string> _sent = [];

    [Fact]
    public void ThePacketIsSixTimesFfAndTheAddressSixteenTimes()
    {
        var packet = WakePacket.For(Address);
        Assert.Equal(102, packet.Length);
        Assert.Equal("ffffffffffff" + string.Concat(Enumerable.Repeat("0a1b2c3d4e5f", 16)), Convert.ToHexStringLower(packet));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0a1b2c3d4e")]
    [InlineData("0A1B2C3D4E5F")]
    [InlineData("000000000000")]
    [InlineData("01005e000001")]
    public void RefusesAWrongAddress(string address) => Assert.Throws<ArgumentException>(() => WakePacket.For(address));

    [Theory]
    [InlineData("192.168.1.20", 24, "192.168.1.255")]
    [InlineData("10.20.30.40", 20, "10.20.31.255")]
    [InlineData("172.16.5.4", 12, "172.31.255.255")]
    [InlineData("10.1.2.3", 8, "10.255.255.255")]
    [InlineData("200.1.2.3", 1, "255.255.255.255")]
    [InlineData("192.168.1.1", 30, "192.168.1.3")]
    [InlineData("192.168.1.1", 31, null)]
    [InlineData("100.64.0.7", 32, null)]
    [InlineData("192.168.1.1", 0, null)]
    [InlineData("192.168.1.1", 33, null)]
    [InlineData("fe80::1", 24, null)]
    public void FindsTheBroadcastAddress(string local, int prefixLength, string? expected) =>
        Assert.Equal(expected, new WakeNetwork(IPAddress.Parse(local), prefixLength).Broadcast?.ToString());

    [Fact]
    public async Task SendsToEachNetworkThreeTimesOneSecondApart()
    {
        var sending = Sender([Home, Office]).SendAsync([Address, "020304050607"], CancellationToken.None);
        string[] round =
        [
            "192.168.1.20 > 192.168.1.255:9 0a1b2c3d4e5f", "10.20.30.40 > 10.20.31.255:9 0a1b2c3d4e5f",
            "192.168.1.20 > 192.168.1.255:9 020304050607", "10.20.30.40 > 10.20.31.255:9 020304050607"
        ];
        Assert.Equal(round, _sent);
        _clock.Advance(0.9);
        await Task.Delay(50);
        Assert.Equal(4, _sent.Count);
        await AdvanceUntil(0.1, 8);
        await AdvanceUntil(1, 12);
        await sending.WaitAsync(Limits.Wait);
        Assert.Equal([.. round, .. round, .. round], _sent);
        _clock.Advance(10);
        Assert.Equal(12, _sent.Count);
    }

    [Fact]
    public async Task ANetworkThatFailsDoesNotStopTheOthers()
    {
        var sending = Sender([Home, Office], failing: "192.168.1.20").SendAsync([Address], CancellationToken.None);
        Assert.Single(_sent);
        await AdvanceUntil(1, 2);
        await AdvanceUntil(1, 3);
        await sending.WaitAsync(Limits.Wait);
        Assert.All(_sent, sent => Assert.Equal("10.20.30.40 > 10.20.31.255:9 0a1b2c3d4e5f", sent));
    }

    [Fact]
    public async Task SkipsANetworkWithoutABroadcastAddress()
    {
        using var stop = new CancellationTokenSource();
        var sending = Sender([new(IPAddress.Parse("100.64.0.7"), 32), Home]).SendAsync([Address], stop.Token);
        Assert.Equal(["192.168.1.20 > 192.168.1.255:9 0a1b2c3d4e5f"], _sent);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending.WaitAsync(Limits.Wait));
    }

    [Fact]
    public async Task CancellingStopsTheRoundsThatAreLeft()
    {
        using var stop = new CancellationTokenSource();
        var sending = Sender([Home]).SendAsync([Address], stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending.WaitAsync(Limits.Wait));
        _clock.Advance(5);
        Assert.Single(_sent);
    }

    [Fact]
    public async Task SendsNothingWhenAlreadyCancelled()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Sender([Home]).SendAsync([Address], new(canceled: true)));
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task TheDatagramArrivesOnThisPc()
    {
        using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        await WakeUdp.SendAsync(IPAddress.Loopback, (IPEndPoint)receiver.Client.LocalEndPoint!, WakePacket.For(Address), CancellationToken.None);
        var received = await receiver.ReceiveAsync().WaitAsync(Limits.Wait);
        Assert.Equal(102, received.Buffer.Length);
        Assert.Equal("127.0.0.1", received.RemoteEndPoint.Address.ToString());
    }

    [Fact]
    public void ReadsOnlyIpv4NetworksOfThisPc() => Assert.All(WakeUdp.Networks(), network =>
    {
        Assert.Equal(AddressFamily.InterNetwork, network.Local.AddressFamily);
        Assert.False(IPAddress.IsLoopback(network.Local));
        Assert.InRange(network.PrefixLength, 0, 32);
    });

    private WakeSender Sender(IReadOnlyList<WakeNetwork> networks, string? failing = null) => new(() => networks, (from, to, packet, _) =>
    {
        if (from.ToString() == failing) throw new SocketException((int)SocketError.NetworkUnreachable);
        lock (_sent) _sent.Add($"{from} > {to} {Convert.ToHexStringLower(packet.Span[6..12])}");
        return Task.CompletedTask;
    }, _clock);

    private async Task AdvanceUntil(double seconds, int count)
    {
        _clock.Advance(seconds);
        await Limits.Until(() =>
        {
            lock (_sent) return _sent.Count == count;
        });
        await Task.Delay(50);
    }
}
