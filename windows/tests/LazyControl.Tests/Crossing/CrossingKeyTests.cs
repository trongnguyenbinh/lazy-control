using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Crossing;

public sealed class CrossingKeyTests : IAsyncLifetime
{
    private const string Blue = "AA:BB";
    private const string Pc = "pc:other";
    private const int LeftCtrl = 0x1D, LeftShift = 0x2A, RightShift = 0x36, LeftAlt = 0x38, LetterA = 0x1E, Extended = 0x10000;
    private const byte KeyboardReport = 1;
    private readonly TestFolder _folder = new();
    private readonly RecordingLink _link = new();
    private readonly QuietEntrance _entrance = new();
    private readonly DeviceProfileStore _profiles;
    private readonly SwitchController _controller;
    private readonly ConcurrentQueue<MessageId> _notices = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _running;

    public CrossingKeyTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Blue, "Blue").Approve().PlacedAt("One", ScreenEdge.Right).Calibrated(1000, 1000));
        _profiles.Save(new DeviceProfile(Pc, "Other").Approve().PlacedAt("One", ScreenEdge.Left));
        _link.Devices = [new(Blue, "Blue"), new(Pc, "Other")];
        _controller = new(_link, _profiles, () => new([new("One", 0, 0, 1920, 1080)]), (_, _) => { }, _ => Task.CompletedTask, pcs: _entrance);
        _controller.Notice += notice => _notices.Enqueue(notice.Id);
        _running = Task.Run(() => _controller.RunAsync(_stop.Token));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _stop.CancelAsync();
        await _running.WaitAsync(Limits.Wait);
        _folder.Dispose();
    }

    [Fact]
    public async Task WithoutAKeyThePushAloneCrosses()
    {
        Assert.Equal(CrossingKey.None, _controller.CrossingKey);
        Push();
        await Limits.Until(() => _controller.Target == Blue);
    }

    [Theory]
    [InlineData(CrossingKey.Ctrl, LeftCtrl)]
    [InlineData(CrossingKey.Ctrl, LeftCtrl | Extended)]
    [InlineData(CrossingKey.Shift, LeftShift)]
    [InlineData(CrossingKey.Shift, RightShift)]
    [InlineData(CrossingKey.Shift, RightShift | Extended)]
    [InlineData(CrossingKey.Alt, LeftAlt)]
    [InlineData(CrossingKey.Alt, LeftAlt | Extended)]
    public async Task ThePushCrossesOnlyWhileTheKeyIsHeld(CrossingKey key, int keyId)
    {
        _controller.CrossingKey = key;
        await AssertPushStaysAsync();
        Key(LetterA, true);
        await AssertPushStaysAsync();
        Key(LetterA, false);
        Key(keyId, true);
        Key(keyId, false);
        await AssertPushStaysAsync();
        Key(keyId, true);
        Push();
        await Limits.Until(() => _controller.Target == Blue);
    }

    [Fact]
    public async Task PushesWithoutTheKeyDoNotCount()
    {
        _controller.CrossingKey = CrossingKey.Ctrl;
        _controller.LocalMoved(1930, 540);
        Key(LeftCtrl, true);
        _controller.LocalMoved(1923, 540);
        await SettleAsync();
        Assert.Null(_controller.Target);
    }

    [Fact]
    public async Task ALockedPointerStaysAlsoWithTheKey()
    {
        _controller.CrossingKey = CrossingKey.Ctrl;
        _controller.SetLocked(true);
        Key(LeftCtrl, true);
        await AssertPushStaysAsync();
    }

    [Fact]
    public async Task TheHeldKeyStaysWithThisPcOnTheWayOut()
    {
        _controller.CrossingKey = CrossingKey.Ctrl;
        Assert.False(Key(LeftCtrl, true));
        Push();
        await Limits.Until(() => _controller.Target == Blue);
        Assert.False(Key(LeftCtrl, true));
        Assert.False(Key(LeftCtrl, false));
        Assert.True(Key(LetterA, true));
        await Limits.Until(() => _link.Keyboard.Count == 1);
        Assert.Equal([0, 0, 4, 0, 0, 0, 0, 0], _link.Keyboard.Single());
    }

    [Fact]
    public async Task TheWayBackFromABluetoothDeviceNeedsTheKeyAndReleasesIt()
    {
        _controller.CrossingKey = CrossingKey.Ctrl;
        await EnterAsync(Blue, 1960);
        await PushBackAsync();
        Assert.Equal(Blue, _controller.Target);
        Assert.True(Key(LeftCtrl, true));
        await PushBackAsync();
        await Limits.Until(() => _controller.Target is null);
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 0], _link.Keyboard.Last());
        Assert.True(Key(LeftCtrl, true));
        Assert.True(Key(LeftCtrl, false));
        Assert.False(Key(LeftCtrl, true));
        Assert.False(Key(LeftCtrl, false));
    }

    [Fact]
    public async Task TheWayBackFromAPcNeedsTheKey()
    {
        _controller.CrossingKey = CrossingKey.Shift;
        await EnterAsync(Pc, -40);
        _entrance.PushBack(Pc);
        await SettleAsync();
        Assert.Equal(Pc, _controller.Target);
        Key(LeftShift, true);
        _entrance.PushBack(Pc);
        await Limits.Until(() => _controller.Target is null);
        Assert.True(Key(LeftShift, false));
    }

    [Fact]
    public async Task TheKeyHeldAllTheTimeCrossesBothWays()
    {
        _controller.CrossingKey = CrossingKey.Ctrl;
        Key(LeftCtrl, true);
        Push(-40);
        await Limits.Until(() => _controller.Target == Pc);
        _entrance.PushBack(Pc);
        await Limits.Until(() => _controller.Target is null);
        Push(-40);
        await Limits.Until(() => _controller.Target == Pc);
        Assert.False(Key(LeftCtrl, false));
    }

    [Theory]
    [InlineData(CrossingKey.Ctrl)]
    [InlineData(CrossingKey.Alt)]
    [InlineData(CrossingKey.Shift)]
    public async Task TheWayOutByShortcutNeedsNoOtherKey(CrossingKey key)
    {
        _controller.CrossingKey = key;
        await EnterAsync(Blue, 1960);
        Key(LeftCtrl, true);
        Key(LeftAlt, true);
        Assert.True(_controller.Router.Key(0x10, 0x51, true));
        Assert.False(_controller.Router.Remote);
        await Limits.Until(() => _controller.Target is null);
    }

    [Fact]
    public async Task TheSwitchAndTheShortcutChangeTheSameLock()
    {
        _controller.SetLocked(true);
        _controller.SetLocked(true);
        Assert.True(_controller.Locked);
        await SettleAsync(turns: 1);
        Assert.False(_controller.Locked);
        Assert.Equal([MessageId.PointerLocked, MessageId.PointerUnlocked], _notices);
    }

    private async Task EnterAsync(string address, int x)
    {
        var key = _controller.CrossingKey;
        _controller.CrossingKey = CrossingKey.None;
        Push(x);
        await Limits.Until(() => _controller.Target == address);
        await SettleAsync();
        _controller.CrossingKey = key;
        await Task.Delay(900);
    }

    private async Task PushBackAsync()
    {
        for (var push = 0; push < 20 && _controller.Target is not null; push++)
        {
            _controller.Router.Move(-200, 0);
            await Task.Delay(10);
        }
        await SettleAsync();
    }

    private async Task AssertPushStaysAsync()
    {
        Push();
        await SettleAsync();
        Assert.Null(_controller.Target);
    }

    private void Push(int x = 1960) => _controller.LocalMoved(x, 540);

    private bool Key(int keyId, bool down) => _controller.Router.Key(keyId, 0, down);

    private async Task SettleAsync(int turns = 2)
    {
        for (var turn = 0; turn < turns; turn++)
        {
            var locked = _controller.Locked;
            _controller.Router.Key(LeftCtrl | Extended, 0x11, true);
            _controller.Router.Key(LeftAlt | Extended, 0x12, true);
            _controller.Router.Key(0x46, 0x91, true);
            _controller.Router.Key(0x46, 0x91, false);
            _controller.Router.Key(LeftAlt | Extended, 0x12, false);
            _controller.Router.Key(LeftCtrl | Extended, 0x11, false);
            await Limits.Until(() => _controller.Locked != locked);
        }
    }

    private sealed class RecordingLink : IHidLink
    {
        public IReadOnlyList<RemoteDevice> Devices { get; set; } = [];
        public ConcurrentQueue<byte[]> Keyboard { get; } = [];
        public event Action? DevicesChanged { add { } remove { } }

        public Task SendAsync(string address, byte reportId, byte[] report)
        {
            if (reportId == KeyboardReport) Keyboard.Enqueue(report);
            return Task.CompletedTask;
        }
    }

    private sealed class QuietEntrance : IPcEntrance
    {
        public event Action<string, double>? EdgeReached;
        public event Action<string>? TakenBack { add { } remove { } }
        public event Action<string>? Blocked { add { } remove { } }
        public event Action<string>? Unblocked { add { } remove { } }
        public event Action? StatesChanged { add { } remove { } }

        public PhoneControl? StateOf(string address) => null;

        public void PushBack(string address) => EdgeReached?.Invoke(address, 0.5);

        public Task<EnterResult> EnterAsync(string address, ScreenEdge? edge, double fraction) => Task.FromResult(EnterResult.Accepted);

        public Task<WriteResult> WriteAsync(string address, string text) => Task.FromResult(WriteResult.Sent);

        public Task LeaveAsync(string address) => Task.CompletedTask;
    }
}
