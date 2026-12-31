using System.Collections.Concurrent;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class RemoteControlTests : IDisposable
{
    private const string Desk = "pc:desk", Laptop = "pc:laptop";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}");
    private readonly CancellationTokenSource _stop = new();
    private readonly FakePort _deskPort = new(Desk), _laptopPort = new(Laptop);
    private readonly FakePlayer _player = new();
    private readonly DeviceProfileStore _deskProfiles, _laptopProfiles;
    private readonly PcEntrance _entrance;
    private readonly SwitchController _controller;
    private readonly RemoteControl _remote;
    private readonly ConcurrentQueue<MessageId> _notices = new();
    private readonly ConcurrentQueue<(int X, int Y)> _deskCursor = new();
    private readonly Task _run;
    private volatile bool _isFree = true;

    public RemoteControlTests()
    {
        _deskPort.Peer = _laptopPort;
        _laptopPort.Peer = _deskPort;
        _deskProfiles = new(Path.Combine(_folder, "desk.json"));
        _deskProfiles.Save(new DeviceProfile(Laptop, "Laptop") { Approved = true, Monitor = "D", Edge = ScreenEdge.Right });
        _laptopProfiles = new(Path.Combine(_folder, "laptop.json"));
        _laptopProfiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ControlsThisPc = true });
        _entrance = new(_deskPort);
        _controller = new(new DeviceLinks(new NoPhones(), _deskPort), _deskProfiles, () => new([new("D", 0, 0, 1920, 1080)]),
            (x, y) => _deskCursor.Enqueue((x, y)), _ => Task.CompletedTask, pcs: _entrance);
        _controller.Notice += notice => _notices.Enqueue(notice.Id);
        _remote = new(_laptopPort, _laptopProfiles, () => new([new("L", 0, 0, 1000, 500), new("R", 1000, 0, 2000, 500)]), _player,
            _ => _isFree);
        _run = Task.Run(() => _controller.RunAsync(_stop.Token));
    }

    public void Dispose()
    {
        _stop.Cancel();
        _run.Wait(5000);
        _remote.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task Crossing_the_edge_puts_the_cursor_on_the_opposite_edge()
    {
        await CrossAsync();

        Assert.Equal(Desk, _remote.Controller);
        Assert.InRange(_player.Cursor.X, 0, 10);
        Assert.InRange(_player.Cursor.Y, 240, 260);
    }

    [Fact]
    public async Task Moves_cross_all_monitors_and_stop_at_the_outer_edge()
    {
        await CrossAsync();
        var start = _player.Cursor;

        _controller.Router.Move(1200, 30);
        await Until(() => _player.Cursor == (start.X + 1200, start.Y + 30));
        _controller.Router.Move(5000, 0);
        await Until(() => _player.Cursor.X == 1999);

        Assert.Equal(Laptop, _controller.Target);
    }

    [Fact]
    public async Task Pushing_back_through_the_edge_returns_to_the_same_height()
    {
        await CrossAsync();
        _controller.Router.Move(0, 125);
        await Until(() => _player.Cursor.Y > 360);
        var height = _player.Cursor.Y;

        _controller.Router.Move(-60, 0);

        await Until(() => _controller.Target is null && _remote.Controller is null);
        var (x, y) = _deskCursor.Last();
        Assert.InRange(x, 1900, 1919);
        Assert.InRange(y, height * 1080 / 500 - 5, height * 1080 / 500 + 5);
    }

    [Fact]
    public async Task A_held_button_keeps_the_pointer_on_the_other_pc()
    {
        await CrossAsync();
        _controller.Router.Button(MouseButtons.Left, true);
        _controller.Router.Move(-100, 0);
        await Until(() => _player.Cursor.X == 0);
        _controller.Router.Button(MouseButtons.Left, false);
        await Until(() => _player.Log.Contains("Left up"));

        Assert.Equal(Laptop, _controller.Target);
    }

    [Fact]
    public async Task A_locked_pointer_stays_on_the_other_pc()
    {
        await CrossAsync();
        _controller.SetLocked(true);

        _controller.Router.Move(-100, 0);
        await Until(() => _player.Cursor.X == 0);
        await Task.Delay(100);

        Assert.Equal(Laptop, _controller.Target);
    }

    [Fact]
    public async Task Keys_arrive_and_are_released_on_return()
    {
        await CrossAsync();

        _controller.Router.Key(0x2A, 0xA0, true);
        _controller.Router.Key(0x1E, 0x41, true);
        await Until(() => _player.Log.Contains("1E down"));
        _controller.ReturnLocal();
        await Until(() => _remote.Controller is null && _controller.Target is null);

        Assert.Equal(["2A down", "1E down", "1E up", "2A up"], _player.Log);
        Assert.Equal(0, _deskPort.Controls);
        Assert.Equal(0, _laptopPort.Controls);
    }

    [Fact]
    public async Task Without_permission_the_other_pc_refuses()
    {
        _laptopProfiles.Update(Desk, saved => saved! with { ControlsThisPc = false });

        Push();
        await Until(() => _notices.Contains(MessageId.PcRefused) && _controller.Target is null);

        Assert.Null(_remote.Controller);
        Assert.False(_controller.Router.Remote);
        Assert.Empty(_player.Moves);
        Assert.Equal(0, _deskPort.Controls);
    }

    [Fact]
    public async Task A_busy_pc_refuses()
    {
        _isFree = false;
        var reclaimed = false;
        _controller.Reclaimed += () => reclaimed = true;

        Push();

        await Until(() => _notices.Contains(MessageId.PcRefused) && _controller.Target is null);
        await Task.Delay(50);
        Assert.Null(_remote.Controller);
        Assert.False(reclaimed);
    }

    [Fact]
    public async Task A_pc_that_does_not_answer_counts_as_refused()
    {
        _deskPort.Peer = null;

        Push();

        await Until(() => _notices.Contains(MessageId.PcRefused) && _controller.Target is null);
        Assert.Equal(PcMessageType.Leave, _deskPort.Sent.Last());
    }

    [Fact]
    public async Task Of_two_pcs_that_enter_each_other_the_higher_one_gives_way()
    {
        _deskPort.Peer = null;
        var entering = _entrance.EnterAsync(Laptop, null, 0.5);

        Assert.True(_entrance.GivesWayTo(Laptop, DeviceKind.Pc, "pc:z"));
        Assert.False(_entrance.GivesWayTo(Laptop, DeviceKind.Pc, "pc:a"));
        Assert.False(_entrance.GivesWayTo("pc:third", DeviceKind.Pc, "pc:z"));
        Assert.Equal(EnterResult.Refused, await entering);
        Assert.False(_entrance.GivesWayTo(Laptop, DeviceKind.Pc, "pc:z"));
    }

    [Fact]
    public async Task Messages_right_after_the_reply_are_not_lost()
    {
        _deskPort.Peer = null;
        var events = new ConcurrentQueue<string>();
        _entrance.Blocked += _ => events.Enqueue("blocked");
        _entrance.TakenBack += _ => events.Enqueue("taken back");
        var entering = _entrance.EnterAsync(Laptop, null, 0.5);

        _deskPort.Raise(Laptop, new(PcMessageType.EnterReply, [1]));
        _deskPort.Raise(Laptop, new(PcMessageType.Blocked, [1]));
        _deskPort.Raise(Laptop, new(PcMessageType.TakeBack, []));

        Assert.Equal(EnterResult.Accepted, await entering);
        Assert.Equal(["blocked", "taken back"], events);
    }

    [Fact]
    public async Task Taking_back_before_the_reply_ends_the_entering()
    {
        _deskPort.Peer = null;
        var entering = _entrance.EnterAsync(Laptop, null, 0.5);

        _deskPort.Raise(Laptop, new(PcMessageType.TakeBack, []));
        _deskPort.Raise(Laptop, new(PcMessageType.EnterReply, [1]));

        Assert.Equal(EnterResult.TakenBack, await entering);
    }

    [Fact]
    public async Task After_dispose_nobody_enters()
    {
        await CrossAsync();
        _remote.Dispose();
        Assert.Null(_remote.Controller);
        await Until(() => _controller.Target is null);

        _laptopPort.Raise(Desk, new(PcMessageType.Enter, PcJson.Write(new PcEnter(0, 0.5))));

        Assert.Null(_remote.Controller);
    }

    [Fact]
    public async Task A_key_released_behind_a_protected_window_is_released_again_afterwards()
    {
        await CrossAsync();
        _controller.Router.Key(0x1E, 0x41, true);
        await Until(() => _player.Log.Contains("1E down"));
        _player.IsBlocked = true;
        _controller.ReturnLocal();
        await Until(() => _remote.Controller is null);
        await Task.Delay(700);
        Assert.Equal(["1E down", "1E up"], _player.Log);

        _player.IsBlocked = false;

        await Until(() => _player.Log.Count == 3);
        Assert.Equal("1E up", _player.Log.Last());
    }

    [Fact]
    public void A_missed_release_comes_before_the_next_press()
    {
        var player = new FakePlayer();
        var reports = new ReportPlayer(player, () => 0);
        reports.Play(2, Hid.Mouse(MouseButtons.Left, 0, 0));
        player.IsBlocked = true;
        reports.Release();
        reports.ReleaseMissed();
        Assert.True(reports.HasMissed);
        player.IsBlocked = false;

        reports.Play(2, Hid.Mouse(MouseButtons.Left, 0, 0));

        Assert.False(reports.HasMissed);
        Assert.Equal(["Left down", "Left up", "Left up", "Left down"], player.Log);
    }

    [Fact]
    public async Task Entering_again_releases_what_was_held()
    {
        await CrossAsync();
        _controller.Router.Key(0x1E, 0x41, true);
        await Until(() => _player.Log.Contains("1E down"));

        _laptopPort.Raise(Desk, new(PcMessageType.Enter, PcJson.Write(new PcEnter(0, 0.5))));

        Assert.Equal("1E up", _player.Log.Last());
        Assert.Equal(1, _laptopPort.Controls);
    }

    [Fact]
    public async Task The_return_shortcut_on_a_controlled_pc_asks_to_take_back()
    {
        var reclaimed = 0;
        _controller.Reclaimed += () => reclaimed++;
        _controller.Router.Key(0x1D, 0xA2, true);
        _controller.Router.Key(0x38, 0xA4, true);
        Assert.False(_controller.Router.Key(0x10, 0x51, true));
        _controller.Router.Key(0x10, 0x51, false);

        _controller.Router.Controlled = true;
        Assert.True(_controller.Router.Key(0x10, 0x51, true));

        await Until(() => reclaimed == 1);
    }

    [Fact]
    public async Task Reports_without_control_are_ignored()
    {
        await _deskPort.SendAsync(Laptop, PcMessageType.Report, new byte[] { 1, 0, 0, 4, 0, 0, 0, 0, 0 });

        Assert.Empty(_player.Log);
    }

    [Fact]
    public async Task A_third_pc_cannot_enter_or_end_control()
    {
        _laptopProfiles.Save(new DeviceProfile("pc:third", "Third") { Approved = true, ControlsThisPc = true });
        await CrossAsync();

        _laptopPort.Raise("pc:third", new(PcMessageType.Enter, PcJson.Write(new PcEnter(0, 0.5))));
        _laptopPort.Raise("pc:third", new(PcMessageType.Leave, []));

        Assert.Equal(Desk, _remote.Controller);
    }

    [Fact]
    public async Task Taking_the_permission_away_ends_control_and_releases()
    {
        await CrossAsync();
        _controller.Router.Key(0x1E, 0x41, true);
        await Until(() => _player.Log.Contains("1E down"));

        _laptopProfiles.Update(Desk, saved => saved! with { ControlsThisPc = false });

        Assert.Null(_remote.Controller);
        Assert.Equal("1E up", _player.Log.Last());
        await Until(() => _controller.Target is null);
    }

    [Fact]
    public async Task Losing_the_link_releases_on_the_other_pc()
    {
        await CrossAsync();
        _controller.Router.Key(0x1E, 0x41, true);
        await Until(() => _player.Log.Contains("1E down"));

        _laptopPort.Disconnect();

        Assert.Null(_remote.Controller);
        Assert.Equal("1E up", _player.Log.Last());
    }

    [Fact]
    public async Task Moving_the_mouse_of_the_other_pc_takes_it_back()
    {
        await CrossAsync();
        var (x, y) = _player.Cursor;

        Assert.True(_remote.LocalMoved(x + 10, y));
        await Task.Delay(50);
        Assert.Equal(Desk, _remote.Controller);
        Assert.True(_remote.LocalMoved(x + 25, y));

        await Until(() => _controller.Target is null && _remote.Controller is null);
        Assert.Contains(MessageId.PcTakenBack, _notices);
        Assert.False(_remote.LocalMoved(x, y));
    }

    [Fact]
    public async Task A_protected_window_is_reported_once()
    {
        await CrossAsync();

        _player.IsBlocked = true;

        await Until(() => _notices.Contains(MessageId.PcBlocked));
        await Task.Delay(700);
        Assert.Single(_notices, MessageId.PcBlocked);
        Assert.Equal(Laptop, _controller.Target);
    }

    [Fact]
    public async Task The_shortcut_enters_a_pc_without_a_position_where_its_cursor_is()
    {
        _deskProfiles.Update(Laptop, saved => saved! with { Monitor = null, Edge = null });
        _player.Cursor = (700, 300);
        _controller.Router.Key(0x1D, 0xA2, true);
        _controller.Router.Key(0x38, 0xA4, true);
        _controller.Router.Key(0x3A, 0x14, true);

        await Until(() => _remote.Controller == Desk);

        Assert.Equal((700, 300), _player.Cursor);
    }

    [Theory]
    [InlineData(false, "L")]
    [InlineData(true, null)]
    public async Task A_position_from_the_other_pc_is_used_only_on_a_free_edge(bool isTaken, string? monitor)
    {
        if (isTaken) _laptopProfiles.Save(new DeviceProfile("000000000001", "iPad") { Approved = true, Monitor = "L", Edge = ScreenEdge.Left });

        await _deskPort.SendAsync(Laptop, PcMessageType.Place, new byte[] { 0 });

        Assert.Equal(monitor, _laptopProfiles.For(Desk)!.Monitor);
    }

    [Fact]
    public async Task An_own_position_is_not_replaced()
    {
        _laptopProfiles.Update(Desk, saved => saved!.PlacedAt("R", ScreenEdge.Right));

        await _deskPort.SendAsync(Laptop, PcMessageType.Place, new byte[] { 0 });

        Assert.Equal(ScreenEdge.Right, _laptopProfiles.For(Desk)!.Edge);
    }

    [Fact]
    public void Keys_repeat_until_released_and_modifiers_do_not()
    {
        var now = 0L;
        var player = new FakePlayer();
        var reports = new ReportPlayer(player, () => now);
        reports.Play(1, Hid.Keyboard(Modifiers.LeftShift, 0x04));
        now = 499;
        reports.Repeat();
        Assert.Equal(["2A down", "1E down"], player.Log);
        now = 500;
        reports.Repeat();
        reports.Repeat();
        now = 530;
        reports.Repeat();
        Assert.Equal(["2A down", "1E down", "1E down", "1E down"], player.Log);

        reports.Play(1, Hid.Keyboard(Modifiers.LeftShift));
        now = 5000;
        reports.Repeat();

        Assert.Equal("1E up", player.Log.Last());
    }

    [Fact]
    public void Media_keys_buttons_and_wheel_are_played()
    {
        var player = new FakePlayer();
        var reports = new ReportPlayer(player, () => 0);

        reports.Play(3, Hid.Consumer(0x00E9));
        reports.Play(3, Hid.Consumer(0));
        Assert.Equal((-5, 7), reports.Play(2, Hid.Mouse(MouseButtons.Right | MouseButtons.Back, -5, 7, -2, 3)));
        reports.Release();

        Assert.Equal(["media AF down", "media AF up", "Right down", "Back down", "wheel -2", "pan 3", "Right up", "Back up"], player.Log);
    }

    [Theory]
    [InlineData(0, 1920)]
    [InlineData(1919, 1920)]
    [InlineData(1234, 3440)]
    [InlineData(5759, 5760)]
    [InlineData(1, 7)]
    public void An_absolute_position_lands_on_the_same_pixel(int offset, int size) =>
        Assert.Equal(offset, (int)((long)InputPlayer.ToAbsolute(offset, size) * size / 65536));

    [Fact]
    public void Every_key_that_is_sent_can_be_played()
    {
        foreach (var keyId in Enumerable.Range(0, 0x60).SelectMany(scan => new[] { scan, scan | 0x10000 }))
            if (KeyMap.TryGetUsage(keyId, out var usage))
            {
                Assert.True(KeyMap.TryGetKey(usage, out var back));
                Assert.True(KeyMap.TryGetUsage(back, out var again));
                Assert.Equal(usage, again);
            }
    }

    private void Push()
    {
        _controller.LocalMoved(1930, 540);
        _controller.LocalMoved(1930, 540);
    }

    private async Task CrossAsync()
    {
        Push();
        await Until(() => _controller.Target == Laptop && _remote.Controller == Desk && _player.Moves.Count > 0);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500; i++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }
        Assert.Fail("The condition was not met within 5 s.");
    }

    private sealed class NoPhones : IHidLink
    {
        public IReadOnlyList<RemoteDevice> Devices => [];

        public event Action? DevicesChanged
        {
            add { }
            remove { }
        }

        public Task SendAsync(string address, byte reportId, byte[] report) => throw new IOException("There is no phone.");
    }

    private sealed class FakePort(string ownAddress) : IPcPort
    {
        private int _controls;
        private volatile bool _isConnected = true;

        public volatile FakePort? Peer;
        public ConcurrentQueue<PcMessageType> Sent { get; } = new();
        public int Controls => _controls;
        public IReadOnlyList<RemoteDevice> Devices =>
            _isConnected ? [new(ownAddress == Desk ? Laptop : Desk, "Other"), new("pc:third", "Third")] : [];

        public event Action? DevicesChanged;
        public event Action<string, PcMessage>? Received;
        public OpenFileLink? OpenFiles { get; set; }

        public event Action<string, int>? Connected
        {
            add { }
            remove { }
        }

        public void SetFiles(string address, bool on) => throw new NotSupportedException();

        public Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default)
        {
            Sent.Enqueue(type);
            if (address != "pc:third") Peer?.Raise(ownAddress, new(type, content.ToArray()));
            return Task.CompletedTask;
        }

        public void SetControl(string address, bool active) => Interlocked.Add(ref _controls, active ? 1 : -1);

        public void Raise(string address, PcMessage message) => Received?.Invoke(address, message);

        public void Disconnect()
        {
            _isConnected = false;
            DevicesChanged?.Invoke();
        }
    }

    private sealed class FakePlayer : IInputPlayer
    {
        private readonly object _gate = new();
        private (int X, int Y) _cursor;

        public ConcurrentQueue<string> Log { get; } = new();
        public ConcurrentQueue<(int X, int Y)> Moves { get; } = new();

        public (int X, int Y) Cursor
        {
            get { lock (_gate) return _cursor; }
            set { lock (_gate) _cursor = value; }
        }

        public bool IsBlocked { get; set; }
        public int RepeatDelayMs => 500;
        public int RepeatIntervalMs => 30;

        public void MoveTo(int x, int y)
        {
            Cursor = (x, y);
            Moves.Enqueue((x, y));
        }

        public void Button(MouseButtons button, bool down) => Log.Enqueue($"{button} {(down ? "down" : "up")}");
        public void Wheel(int notches, bool horizontal) => Log.Enqueue($"{(horizontal ? "pan" : "wheel")} {notches}");
        public void Key(int keyId, bool down) => Log.Enqueue($"{keyId:X2} {(down ? "down" : "up")}");
        public void Media(int virtualKey, bool down) => Log.Enqueue($"media {virtualKey:X2} {(down ? "down" : "up")}");
        public void Text(string text) => Log.Enqueue($"text {text}");
        public void VirtualKey(int virtualKey, bool down) => Log.Enqueue($"virtual {virtualKey:X2} {(down ? "down" : "up")}");
    }
}
