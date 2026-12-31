using System.Net;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class ShareNetworkTests : IClassFixture<TestKeys>, IDisposable
{
    private const string Place = @"D:\Lazy Control Shared";
    private readonly TestFolder _folder = new();
    private readonly List<IDisposable> _parts = [];
    private readonly TestKeys _keys;

    public ShareNetworkTests(TestKeys keys) => _keys = keys;

    public void Dispose()
    {
        for (var part = _parts.Count - 1; part >= 0; part--) _parts[part].Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Fact]
    public async Task Access_reaches_the_other_pc_over_the_network_and_ends_there_too()
    {
        var (desk, laptop) = (new Peer(this, "Desk"), new Peer(this, "Laptop"));
        desk.Pair(laptop);
        laptop.Pair(desk);
        desk.Shared.SetFolder(Place);
        desk.Shared.SetRight(laptop.Address, "Laptop", FolderRight.Change);
        desk.Shared.SetupDone(desk.Shared.PlanSetup());
        desk.Network.Start();
        laptop.Network.Start();

        await Limits.Until(() => laptop.Remote.For(desk.Address) is not null, 15);
        var access = desk.Shared.AccessFor(laptop.Address)!;
        Assert.Equal(new ShareOffer("Lazy Control Shared", FolderRight.Change, $@"DESK\{access.Account}", access.Password), laptop.Remote.For(desk.Address));
        Assert.Null(desk.Remote.For(laptop.Address));

        desk.Shared.SetRight(laptop.Address, "Laptop", null);
        await Limits.Until(() => laptop.Remote.For(desk.Address) is null);
        Assert.Contains(laptop.Port.Devices, device => device.Address == desk.Address);
    }

    private T Keep<T>(T part) where T : IDisposable
    {
        _parts.Add(part);
        return part;
    }

    private sealed class Peer
    {
        public Peer(ShareNetworkTests test, string name)
        {
            Profiles = test._folder.Profiles($"{name}.json");
            Shared = test.Keep(new SharedFolder(new SharedFolderStore(Path.Combine(test._folder.Path, $"{name}-shared.json")), new QuietSystem(), isOn: true, TimeProvider.System));
            test.Keep(new ShareOffers(Port, Profiles, Shared, name.ToUpperInvariant(), TimeProvider.System));
            Remote = test.Keep(new RemoteShares(Port, Profiles, TimeProvider.System));
            Network = test.Keep(new PcNetwork(test.Keep(test._keys.Open(Path.Combine(test._folder.Path, $"{name}.cer"))), name, Profiles,
                new() { Bind = IPAddress.Loopback, Port = 0, Discover = false, SecondDialMs = 500 }));
            Port.Use(Network);
        }

        public PcPort Port { get; } = new();
        public PcNetwork Network { get; }
        public DeviceProfileStore Profiles { get; }
        public SharedFolder Shared { get; }
        public RemoteShares Remote { get; }
        public string Address => DeviceProfile.PcAddress(Network.Id);

        public void Pair(Peer other) =>
            Profiles.Save(new DeviceProfile(other.Address, "Other") { Approved = true, Host = $"127.0.0.1:{other.Network.Port}" });
    }
}
