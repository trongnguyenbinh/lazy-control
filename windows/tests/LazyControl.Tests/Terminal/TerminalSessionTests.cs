using System.Collections.Concurrent;
using System.Net;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalSessionTests : IClassFixture<TestKeys>, IDisposable
{
    private readonly TestFolder _folder = new();
    private readonly TestKeys _keys;
    private readonly List<IDisposable> _parts = [];

    public TerminalSessionTests(TestKeys keys) => _keys = keys;

    public void Dispose()
    {
        for (var part = _parts.Count - 1; part >= 0; part--) _parts[part].Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Fact]
    public async Task Terminal_messages_of_a_newer_app_do_not_end_the_session()
    {
        var (one, two) = await ConnectAsync();
        var received = new ConcurrentQueue<PcMessageType>();
        two.Received += (_, message) => received.Enqueue(message.Type);

        await one.SendAsync(Address(two), PcMessageType.TerminalState, TerminalMessage.Write(new TerminalOffer(TerminalState.Off)));
        await one.SendAsync(Address(two), PcMessageType.TerminalOpen, TerminalMessage.WriteOpen(1, ShellKind.Cmd));
        await one.SendAsync(Address(two), PcMessageType.TerminalReply, TerminalMessage.Write(new TerminalReply(1, null)));
        await one.SendAsync(Address(two), PcMessageType.TakeBack, default);

        await Limits.Until(() => received.Contains(PcMessageType.TakeBack));
        Assert.DoesNotContain(received, type => type is >= PcMessageType.TerminalState and <= PcMessageType.TerminalEnded);
        Assert.Single(two.Devices);
    }

    [Fact]
    public async Task Input_on_the_connection_of_the_session_ends_it()
    {
        var (one, two) = await ConnectAsync();
        var ended = 0;
        two.DevicesChanged += () => ended += two.Devices.Count == 0 ? 1 : 0;

        await one.SendAsync(Address(two), PcMessageType.TerminalInput, TerminalMessage.Write(new TerminalBytes(1, "a"u8.ToArray())));

        await Limits.Until(() => ended > 0);
    }

    private async Task<(PcNetwork One, PcNetwork Two)> ConnectAsync()
    {
        var (oneProfiles, twoProfiles) = (_folder.Profiles("one.json"), _folder.Profiles("two.json"));
        var (one, two) = (Create("One", oneProfiles), Create("Two", twoProfiles));
        Pair(oneProfiles, two);
        Pair(twoProfiles, one);
        one.Start();
        two.Start();
        await Limits.Until(() => one.Devices.Count == 1 && two.Devices.Count == 1, 15);
        return (one, two);
    }

    private PcNetwork Create(string name, DeviceProfileStore profiles)
    {
        var identity = Keep(_keys.Open(Path.Combine(_folder.Path, $"{name}.cer")));
        return Keep(new PcNetwork(identity, name, profiles, new() { Bind = IPAddress.Loopback, Port = 0, Discover = false, SecondDialMs = 5000 }));
    }

    private T Keep<T>(T part) where T : IDisposable
    {
        _parts.Add(part);
        return part;
    }

    private static string Address(PcNetwork network) => DeviceProfile.PcAddress(network.Id);

    private static void Pair(DeviceProfileStore profiles, PcNetwork other) =>
        profiles.Save(new DeviceProfile(Address(other), "Other") { Approved = true, Host = $"127.0.0.1:{other.Port}" });
}
