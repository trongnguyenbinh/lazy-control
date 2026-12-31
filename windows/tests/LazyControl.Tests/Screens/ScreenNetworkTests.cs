using System.Collections.Concurrent;
using System.Net;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Screens;

public sealed class ScreenNetworkTests : IClassFixture<TestKeys>, IDisposable
{
    private readonly TestFolder _folder = new();
    private readonly List<IDisposable> _parts = [];
    private readonly TestKeys _keys;
    private int _steadyMs = 10_000;

    public ScreenNetworkTests(TestKeys keys) => _keys = keys;

    public void Dispose()
    {
        for (var part = _parts.Count - 1; part >= 0; part--) _parts[part].Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pictures_travel_whichever_pc_opened_the_session(bool isWatchedLower)
    {
        var (watched, watching) = await ConnectAsync(isWatchedLower);
        var (view, shared, frames) = await WatchAsync(watched, watching);
        await Limits.Until(() => !view.IsWaiting);

        for (uint number = 1; number <= 10; number++)
        {
            NextPicture? next = null;
            await Limits.Until(() => (next = shared.Next(true)) is not null);
            Assert.True(shared.Send(next!.Value, new byte[300_000]));
            await Limits.Until(() => frames.LastOrDefault().Number == number);
            view.Handled(number);
        }
        Assert.Equal(300_000, frames.Last().Picture.Length);
        Assert.True(frames.First().IsAlone);
        Assert.Single(frames, frame => frame.IsAlone);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_connection_closes_after_the_last_view_and_opens_for_the_next_one(bool isWatchedLower)
    {
        var (watched, watching) = await ConnectAsync(isWatchedLower);
        var (view, shared, _) = await WatchAsync(watched, watching);
        await Limits.Until(() => watched.IsOpen && watching.IsOpen);
        view.End();
        await Limits.Until(() => shared.Ended.IsCancellationRequested);
        await Limits.Until(() => !watched.IsOpen && !watching.IsOpen);
        Assert.Contains(watching.Port.Devices, device => device.Address == watched.Address);

        await WatchAsync(watched, watching);
        await Limits.Until(() => watched.IsOpen && watching.IsOpen, 3);
    }

    [Fact]
    public async Task A_message_that_is_not_allowed_closes_only_the_connection_of_the_pictures()
    {
        var (watched, watching) = await ConnectAsync(isWatchedLower: true);
        var (view, shared, frames) = await WatchAsync(watched, watching);
        await Limits.Until(() => watched.IsOpen && watching.IsOpen);
        var closed = 0;
        watching.Port.ScreenChanged += (_, isOpen) => closed += isOpen ? 0 : 1;

        await watching.Port.SendAsync(watched.Address, PcMessageType.FrameShown, ScreenMessage.WriteShown(1, 99));
        await Limits.Until(() => closed == 1);
        await Limits.Until(() => watched.IsOpen && watching.IsOpen);

        Assert.False(view.IsEnded);
        NextPicture? next = null;
        await Limits.Until(() => (next = shared.Next(false)) is not null);
        Assert.True(next!.Value.IsAlone);
        shared.Send(next.Value, [1]);
        await Limits.Until(() => frames.Count == 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Three_early_breaks_in_a_row_end_the_view(bool isWatchedLower)
    {
        var (watched, watching) = await ConnectAsync(isWatchedLower);
        var opened = 0;
        BreakEachConnection(watching, () => Interlocked.Increment(ref opened));
        var (view, shared, _) = await WatchAsync(watched, watching);

        await Limits.Until(() => view.IsEnded && shared.Ended.IsCancellationRequested);
        Assert.Equal(ViewReason.Failed, view.State!.Reason);
        Assert.Equal(3, Volatile.Read(ref opened));
    }

    [Fact]
    public async Task Breaks_after_a_steady_time_are_not_counted()
    {
        _steadyMs = 0;
        var (watched, watching) = await ConnectAsync(isWatchedLower: true);
        var opened = 0;
        BreakEachConnection(watching, () => Interlocked.Increment(ref opened));
        var (view, _, _) = await WatchAsync(watched, watching);

        await Limits.Until(() => Volatile.Read(ref opened) >= 5);
        Assert.False(view.IsEnded);
    }

    [Fact]
    public async Task A_connection_with_the_wrong_session_is_refused()
    {
        var (watched, watching) = await ConnectAsync(isWatchedLower: false);
        using var channel = await PcChannel.ConnectAsync("127.0.0.1", watched.Network.Port, watching.Identity, default);
        await channel.SendHelloAsync(new(4, "Other", PcPurpose.Screen, "00112233445566778899aabbccddeeff"), default);

        await Assert.ThrowsAnyAsync<IOException>(() => channel.ReceiveHelloAsync(default).WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.False(watched.IsOpen);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Taking_the_permission_away_ends_the_view_on_both_sides(bool isWatchedLower)
    {
        var (watched, watching) = await ConnectAsync(isWatchedLower);
        var (view, shared, _) = await WatchAsync(watched, watching);
        watched.Profiles.Update(watching.Address, profile => profile!.WithSeesThisPc(false));

        await Limits.Until(() => view.IsEnded && shared.Ended.IsCancellationRequested);
        Assert.Equal(ViewReason.Refused, view.State!.Reason);
        await Limits.Until(() => watching.Views.AccessOf(watched.Address) == ScreenAccess.Off);
    }

    private async Task<(Peer Watched, Peer Watching)> ConnectAsync(bool isWatchedLower)
    {
        Peer[] peers = [new(this, "One"), new(this, "Two")];
        Array.Sort(peers, (one, two) => string.CompareOrdinal(one.Address, two.Address));
        var (watched, watching) = isWatchedLower ? (peers[0], peers[1]) : (peers[1], peers[0]);
        watched.Pair(watching);
        watching.Pair(watched);
        watched.Profiles.Update(watching.Address, profile => profile!.WithSeesThisPc(true));
        watched.Sharing.IsOn = true;
        watched.Network.Start();
        watching.Network.Start();
        await Limits.Until(() => watching.Views.AccessOf(watched.Address) == ScreenAccess.Ready, 15);
        return (watched, watching);
    }

    private static void BreakEachConnection(Peer watching, Action opened) => watching.Port.ScreenChanged += (address, isOpen) =>
    {
        if (!isOpen) return;
        opened();
        _ = watching.Port.SendAsync(address, PcMessageType.FrameShown, ScreenMessage.WriteShown(1, 99));
    };

    private static async Task<(ScreenView View, SharedView Shared, ConcurrentQueue<ScreenFrame> Frames)> WatchAsync(Peer watched, Peer watching)
    {
        SourceList? list = null;
        void Take(string address, SourceList listed) => list = listed;
        watching.Views.Listed += Take;
        Assert.True(watching.Views.Ask(watched.Address, SourceKind.Screens));
        await Limits.Until(() => list is not null);
        watching.Views.Listed -= Take;
        var frames = new ConcurrentQueue<ScreenFrame>();
        var view = watching.Views.Watch(watched.Address, list!.Items[0].Id, ScreenQuality.Balanced, false, frames.Enqueue, _ => { })!;
        await Limits.Until(() => view.State is { Status: ViewStatus.Live });
        return (view, watched.Capture.Started.Last(), frames);
    }

    private T Keep<T>(T part) where T : IDisposable
    {
        _parts.Add(part);
        return part;
    }

    private sealed class Peer
    {
        private volatile bool _isOpen;

        public Peer(ScreenNetworkTests test, string name)
        {
            Profiles = test._folder.Profiles($"{name}.json");
            Capture.OnStart = view => view.Show(1920, 1080, false);
            Port.ScreenChanged += (_, isOpen) => _isOpen = isOpen;
            Sharing = test.Keep(new ScreenSharing(Port, Profiles, Capture, TimeProvider.System));
            Views = test.Keep(new ScreenViews(Port, Profiles, TimeProvider.System));
            Identity = test.Keep(test._keys.Open(Path.Combine(test._folder.Path, $"{name}.cer")));
            Network = test.Keep(new PcNetwork(Identity, name, Profiles,
                new() { Bind = IPAddress.Loopback, Port = 0, Discover = false, SecondDialMs = 5000, ScreenIdleMs = 300, ScreenRetryMs = 300, ScreenSteadyMs = test._steadyMs }));
            Port.Use(Network);
        }

        public PcIdentity Identity { get; }
        public PcPort Port { get; } = new();
        public FakeCapture Capture { get; } = new();
        public PcNetwork Network { get; }
        public DeviceProfileStore Profiles { get; }
        public ScreenSharing Sharing { get; }
        public ScreenViews Views { get; }
        public string Address => DeviceProfile.PcAddress(Network.Id);
        public bool IsOpen => _isOpen;

        public void Pair(Peer other) =>
            Profiles.Save(new DeviceProfile(other.Address, "Other") { Approved = true, Host = $"127.0.0.1:{other.Network.Port}" });
    }
}
