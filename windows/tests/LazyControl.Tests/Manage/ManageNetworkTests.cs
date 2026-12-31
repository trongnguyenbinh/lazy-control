using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class ManageNetworkTests : IClassFixture<TestKeys>, IDisposable
{
    private readonly TestFolder _folder = new();
    private readonly List<IDisposable> _parts = [];
    private readonly TestKeys _keys;

    public ManageNetworkTests(TestKeys keys) => _keys = keys;

    public void Dispose()
    {
        for (var part = _parts.Count - 1; part >= 0; part--) _parts[part].Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Fact]
    public async Task OnePcShowsAndChangesTheVolumeOfTheOther()
    {
        var (laptop, desk) = (new Peer(this, "Laptop"), new Peer(this, "Desk"));
        laptop.Pair(desk, managesThisPc: true);
        desk.Pair(laptop, managesThisPc: false);
        laptop.Start();
        desk.Start();

        await Limits.Until(() => desk.Manager.For(laptop.Address)?.State is { Allowed: true, Volume: 45 }, 15);
        await Limits.Until(() => laptop.Manager.For(desk.Address)?.State is { Allowed: false }, 15);
        desk.Manager.Send(laptop.Address, ManageAction.Volume, 30);
        await Limits.Until(() => desk.Manager.For(laptop.Address)?.State is { Volume: 30 });
        Assert.Equal(["volume 30"], laptop.Machine.Calls);

        laptop.Manager.Send(desk.Address, ManageAction.Mute);
        await Limits.Until(() => laptop.Notices.Contains(new(MessageId.ManageNotAllowed, "Desk")));
        Assert.Empty(desk.Machine.Calls);

        laptop.Profiles.Update(desk.Address, saved => saved!.WithManagesThisPc(false));
        await Limits.Until(() => desk.Manager.For(laptop.Address)?.State is { Allowed: false });
        Assert.Contains(laptop.Port.Devices, device => device.Address == desk.Address);
        Assert.DoesNotContain(laptop.Notices, notice => notice.Id is MessageId.PcUpdate or MessageId.LinkFailed);
    }

    [Fact]
    public async Task ACountdownRunsAndIsCancelledBetweenTwoPcs()
    {
        var (laptop, desk) = (new Peer(this, "Laptop"), new Peer(this, "Desk"));
        laptop.Pair(desk, managesThisPc: true);
        desk.Pair(laptop, managesThisPc: false);
        laptop.Start();
        desk.Start();
        await Limits.Until(() => desk.Manager.For(laptop.Address)?.State is { Allowed: true }, 15);
        desk.Manager.Send(laptop.Address, ManageAction.ShutDown);
        await Limits.Until(() => desk.Manager.For(laptop.Address)?.State is { Countdown: CountdownKind.ShutDown });
        await Task.Delay(1500);
        Assert.InRange(laptop.Managed.Countdown!.SecondsLeft, 25, 29);
        desk.Manager.Send(laptop.Address, ManageAction.Cancel);
        await Limits.Until(() => desk.Manager.For(laptop.Address) is { OwnCountdown: null, State.Countdown: null });
        Assert.Null(laptop.Managed.Countdown);
        Assert.Empty(laptop.Machine.Calls);
        Assert.Contains(laptop.Port.Devices, device => device.Address == desk.Address);
    }

    [Fact]
    public async Task ASilentConnectionStopsTheCountdownWithinTwoSeconds()
    {
        var laptop = new Peer(this, "Laptop");
        using var other = await OldPc.ConnectAsync(this, laptop, 3);
        await other.Control.SendAsync(PcMessageType.Manage, """{"request":1,"action":"shutDown"}"""u8.ToArray(), CancellationToken.None);
        await Limits.Until(() => laptop.Managed.Countdown is not null);
        await Limits.Until(() => laptop.Managed.Countdown is null, 2);
        Assert.Empty(laptop.Port.Devices);
        Assert.Empty(laptop.Machine.Calls);
    }

    [Fact]
    public async Task AnInvalidStateEndsTheSession()
    {
        var laptop = new Peer(this, "Laptop");
        using var old = await OldPc.ConnectAsync(this, laptop, 3);
        await old.Control.SendAsync(PcMessageType.ManageState, "{}"u8.ToArray(), CancellationToken.None);
        await Limits.Until(() => laptop.Port.Devices.Count == 0);
    }

    [Fact]
    public async Task APcWithVersion2KeepsItsSessionAndFiles()
    {
        var laptop = new Peer(this, "Laptop");
        laptop.Files.SetOn(true);
        using var old = await OldPc.ConnectAsync(this, laptop, 2);
        Assert.Contains(new(MessageId.PcUpdate, "Old"), laptop.Notices);

        using var timeout = new CancellationTokenSource(Limits.Wait);
        var first = await old.Control.ReceiveAsync(timeout.Token);
        Assert.Equal(PcMessageType.FilesOn, first.Type);
        Assert.Equal([1], first.Content);
        await old.Control.SendAsync(PcMessageType.FilesOn, new byte[] { 1 }, timeout.Token);
        using var files = await old.OpenAsync(PcPurpose.Files);

        laptop.Managed.SetOn(false);
        laptop.Managed.SetOn(true);
        laptop.Manager.Send(old.Address, ManageAction.Mute);
        laptop.Files.SetOn(false);
        var next = await old.Control.ReceiveAsync(timeout.Token);
        while (next.Type == PcMessageType.Alive) next = await old.Control.ReceiveAsync(timeout.Token);
        Assert.Equal(PcMessageType.FilesOn, next.Type);
        Assert.Contains(laptop.Port.Devices, device => device.Address == old.Address);
    }

    private PcIdentity Identity(string name) => Keep(_keys.Open(Path.Combine(_folder.Path, $"{name}.cer")));

    private T Keep<T>(T part) where T : IDisposable
    {
        _parts.Add(part);
        return part;
    }

    private sealed class Peer
    {
        public Peer(ManageNetworkTests test, string name)
        {
            Profiles = test._folder.Profiles($"{name}.json");
            Managed = test.Keep(new ManagedPc(Port, Profiles, Machine, TimeProvider.System));
            Manager = test.Keep(new PcManager(Port, Profiles, new FakeWake(TimeProvider.System).Sender, TimeProvider.System));
            Files = test.Keep(new FileSharing(Port, Profiles, () => test._folder.Path));
            Manager.Notice += Notices.Enqueue;
            Managed.SetOn(true);
            Manager.SetOn(true);
            Network = test.Keep(new PcNetwork(test.Identity(name), name, Profiles, new() { Bind = IPAddress.Loopback, Port = 0, Discover = false, SecondDialMs = 500 }));
            Network.Notice += Notices.Enqueue;
            Port.Use(Network);
        }

        public PcPort Port { get; } = new();
        public PcNetwork Network { get; }
        public DeviceProfileStore Profiles { get; }
        public FakeMachine Machine { get; } = new();
        public ManagedPc Managed { get; }
        public PcManager Manager { get; }
        public FileSharing Files { get; }
        public ConcurrentQueue<StatusMessage> Notices { get; } = [];
        public string Address => DeviceProfile.PcAddress(Network.Id);

        public void Pair(Peer other, bool managesThisPc) => Profiles.Save(new DeviceProfile(other.Address, "Desk")
        {
            Approved = true, Host = $"127.0.0.1:{other.Network.Port}", ManagesThisPc = managesThisPc
        });

        public void Start() => Network.Start();
    }

    private sealed class OldPc : IDisposable
    {
        private readonly string _token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        private readonly List<PcChannel> _channels = [];
        private readonly PcIdentity _identity;
        private readonly int _port;
        private readonly int _version;

        private OldPc(PcIdentity identity, int port, int version) => (_identity, _port, _version) = (identity, port, version);

        public PcChannel Control { get; private set; } = null!;
        public string Address => DeviceProfile.PcAddress(_identity.Id);

        public static async Task<OldPc> ConnectAsync(ManageNetworkTests test, Peer peer, int version)
        {
            var old = new OldPc(test.Identity("Old"), peer.Network.Port, version);
            peer.Profiles.Save(new DeviceProfile(old.Address, "Old") { Approved = true, ManagesThisPc = true, SendsFiles = true });
            peer.Start();
            old.Control = await old.OpenAsync(PcPurpose.Session);
            await old.OpenAsync(PcPurpose.Data);
            await Limits.Until(() => peer.Port.Devices.Count == 1);
            await Limits.Until(() => version == 3 || !peer.Notices.IsEmpty);
            return old;
        }

        public async Task<PcChannel> OpenAsync(PcPurpose purpose)
        {
            using var timeout = new CancellationTokenSource(Limits.Wait);
            var channel = await PcChannel.ConnectAsync("127.0.0.1", _port, _identity, timeout.Token);
            _channels.Add(channel);
            await channel.SendHelloAsync(new(_version, "Old", purpose, _token), timeout.Token);
            var hello = await channel.ReceiveHelloAsync(timeout.Token);
            Assert.Equal(4, hello.Version);
            Assert.Equal(purpose, hello.Purpose);
            return channel;
        }

        public void Dispose()
        {
            foreach (var channel in _channels) channel.Dispose();
        }
    }
}
