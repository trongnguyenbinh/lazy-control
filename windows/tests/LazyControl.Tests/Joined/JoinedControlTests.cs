using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Joined;

public sealed class JoinedControlTests : IAsyncLifetime
{
    private const string Blue = "AA:BB";
    private const string Net = "pc:tab";
    private readonly TestFolder _folder = new();
    private readonly FakeLink _link = new();
    private readonly FakeEntrance _entrance = new();
    private readonly DeviceProfileStore _profiles;
    private readonly SwitchController _controller;
    private readonly ConcurrentQueue<StatusMessage> _notices = [];
    private readonly ConcurrentQueue<(int, int)> _cursor = [];
    private readonly ConcurrentQueue<StatusMessage> _refusals = [];
    private readonly ConcurrentQueue<string> _order = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _running;

    public JoinedControlTests()
    {
        _profiles = _folder.Profiles();
        _controller = new(_link, _profiles, () => new([new("One", 0, 0, 1920, 1080)]), (x, y) => _cursor.Enqueue((x, y)), _ => Task.CompletedTask, pcs: _entrance);
        _controller.Notice += _notices.Enqueue;
        _controller.Changed += () => _order.Enqueue($"changed {_controller.Target}");
        _controller.EntryRefused += reason =>
        {
            _refusals.Enqueue(reason);
            _order.Enqueue($"refused {_controller.Target}{_controller.Router.Remote}");
        };
        _running = Task.Run(() => _controller.RunAsync(_stop.Token));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _stop.CancelAsync();
        await _running.WaitAsync(Limits.Wait);
        _folder.Dispose();
    }

    [Theory]
    [InlineData(DeviceWay.Automatic, true, true, null, Blue, Blue)]
    [InlineData(DeviceWay.Automatic, true, true, "off", Blue, Blue)]
    [InlineData(DeviceWay.Automatic, true, true, "ready", Blue, Blue)]
    [InlineData(DeviceWay.Automatic, true, false, null, null, Blue)]
    [InlineData(DeviceWay.Automatic, true, false, "off", null, Blue)]
    [InlineData(DeviceWay.Automatic, true, false, "ready", Net, Net)]
    [InlineData(DeviceWay.Automatic, false, true, null, null, null)]
    [InlineData(DeviceWay.Automatic, false, true, "off", null, null)]
    [InlineData(DeviceWay.Automatic, false, true, "ready", Net, Net)]
    [InlineData(DeviceWay.Automatic, false, false, null, null, null)]
    [InlineData(DeviceWay.Automatic, false, false, "off", null, null)]
    [InlineData(DeviceWay.Automatic, false, false, "ready", Net, Net)]
    [InlineData(DeviceWay.Bluetooth, true, true, null, Blue, Blue)]
    [InlineData(DeviceWay.Bluetooth, true, true, "off", Blue, Blue)]
    [InlineData(DeviceWay.Bluetooth, true, true, "ready", Blue, Blue)]
    [InlineData(DeviceWay.Bluetooth, true, false, null, null, Blue)]
    [InlineData(DeviceWay.Bluetooth, true, false, "off", null, Blue)]
    [InlineData(DeviceWay.Bluetooth, true, false, "ready", null, Blue)]
    [InlineData(DeviceWay.Bluetooth, false, true, null, null, null)]
    [InlineData(DeviceWay.Bluetooth, false, true, "off", null, null)]
    [InlineData(DeviceWay.Bluetooth, false, true, "ready", null, null)]
    [InlineData(DeviceWay.Bluetooth, false, false, null, null, null)]
    [InlineData(DeviceWay.Bluetooth, false, false, "off", null, null)]
    [InlineData(DeviceWay.Bluetooth, false, false, "ready", null, null)]
    [InlineData(DeviceWay.Network, true, true, null, null, null)]
    [InlineData(DeviceWay.Network, true, true, "off", null, null)]
    [InlineData(DeviceWay.Network, true, true, "ready", Net, Net)]
    [InlineData(DeviceWay.Network, true, false, null, null, null)]
    [InlineData(DeviceWay.Network, true, false, "off", null, null)]
    [InlineData(DeviceWay.Network, true, false, "ready", Net, Net)]
    [InlineData(DeviceWay.Network, false, true, null, null, null)]
    [InlineData(DeviceWay.Network, false, true, "off", null, null)]
    [InlineData(DeviceWay.Network, false, true, "ready", Net, Net)]
    [InlineData(DeviceWay.Network, false, false, null, null, null)]
    [InlineData(DeviceWay.Network, false, false, "off", null, null)]
    [InlineData(DeviceWay.Network, false, false, "ready", Net, Net)]
    public async Task EachEntryUsesTheWayThatIsReady(DeviceWay way, bool isConnected, bool isCalibrated, string? state, string? atEdge, string? byShortcut)
    {
        Join(ScreenEdge.Right, isCalibrated, way);
        Connect(isConnected, state);
        Push(ScreenEdge.Right);
        await SettleAsync();
        AssertControlled(atEdge);
        _controller.ReturnLocal();
        await SettleAsync();
        _controller.Enter(Blue);
        await SettleAsync();
        AssertControlled(byShortcut);
        _controller.ReturnLocal();
        await SettleAsync();
        Next();
        await SettleAsync();
        AssertControlled(byShortcut);
    }

    [Theory]
    [InlineData(ScreenEdge.Left, DeviceWay.Bluetooth)]
    [InlineData(ScreenEdge.Right, DeviceWay.Bluetooth)]
    [InlineData(ScreenEdge.Left, DeviceWay.Network)]
    [InlineData(ScreenEdge.Right, DeviceWay.Network)]
    public async Task EntersAndReturnsAtTheOnePosition(ScreenEdge edge, DeviceWay way)
    {
        Join(edge, true, way);
        Connect(true, "ready");
        Push(edge);
        await SettleAsync();
        AssertControlled(way == DeviceWay.Bluetooth ? Blue : Net);
        var side = edge == ScreenEdge.Left ? 1 : -1;
        if (way == DeviceWay.Network)
        {
            Assert.Equal([edge == ScreenEdge.Left ? "enter Right" : "enter Left"], _entrance.Log);
            _entrance.PushBack(Net);
        }
        else
        {
            Assert.Empty(_entrance.Log);
            for (var push = 0; push < 100 && _controller.Target is not null; push++)
            {
                _controller.Router.Move(side * 400, 0);
                await Task.Delay(10);
            }
        }
        await Limits.Until(() => _controller.Target is null);
        await SettleAsync();
        Assert.Equal(edge == ScreenEdge.Left, _cursor.Last().Item1 < 100);
    }

    [Theory]
    [InlineData(DeviceWay.Bluetooth, Blue)]
    [InlineData(DeviceWay.Network, Net)]
    public async Task ReportsAndReleasesGoToTheWayInUseOnly(DeviceWay way, string expected)
    {
        Join(ScreenEdge.Right, true, way);
        Connect(true, "ready");
        _controller.Enter(Net);
        await SettleAsync();
        _controller.Router.Key(0x1E, 0x41, true);
        _controller.Router.Button(MouseButtons.Left, true);
        _controller.Router.Move(5, 5);
        _controller.ReturnLocal();
        await SettleAsync();
        Assert.NotEmpty(_link.Sent);
        Assert.All(_link.Sent, address => Assert.Equal(expected, address));
        Assert.Equal(way == DeviceWay.Network ? ["enter Left", "leave"] : [], _entrance.Log);
    }

    [Fact]
    public async Task TheShortcutTakesAJoinedDeviceOnce()
    {
        Join(ScreenEdge.Right, true, DeviceWay.Automatic);
        _profiles.Save(new DeviceProfile("CC:DD", "Other") { Approved = true });
        Connect(true, "ready", "CC:DD");
        var taken = new List<string?>();
        for (var press = 0; press < 3; press++)
        {
            Next();
            await SettleAsync();
            taken.Add(_controller.Target);
            _profiles.SetWay(Net, DeviceWay.Network);
        }
        Assert.Equal([Blue, "CC:DD", null], taken);
    }

    [Fact]
    public async Task TheShortcutTellsWhyTheWayIsNotReady()
    {
        Join(ScreenEdge.Right, true, DeviceWay.Network);
        Connect(true, "off");
        Next();
        await SettleAsync();
        Assert.Equal(new StatusMessage(MessageId.PhoneControlOff, "Tab"), _notices.Single());
        Assert.Null(_controller.Target);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALostWayReturnsAndTheNextEntryUsesTheOther(bool isBluetoothLost)
    {
        Join(ScreenEdge.Right, true, isBluetoothLost ? DeviceWay.Automatic : DeviceWay.Network);
        Connect(true, "ready");
        Push(ScreenEdge.Right);
        await SettleAsync();
        AssertControlled(isBluetoothLost ? Blue : Net);
        _link.Connect(isBluetoothLost ? [Net] : [Blue]);
        await SettleAsync();
        AssertControlled(null);
        _profiles.SetWay(Net, DeviceWay.Automatic);
        Push(ScreenEdge.Right);
        await SettleAsync();
        AssertControlled(isBluetoothLost ? Net : Blue);
    }

    [Theory]
    [InlineData(DeviceWay.Bluetooth, Blue, Net, MessageId.BluetoothWayMissing)]
    [InlineData(DeviceWay.Network, Net, Blue, MessageId.NetworkWayMissing)]
    public async Task ALostChosenWayIsNotReplacedByTheOther(DeviceWay way, string chosen, string other, MessageId reason)
    {
        Join(ScreenEdge.Right, true, way);
        Connect(true, "ready");
        Push(ScreenEdge.Right);
        await SettleAsync();
        AssertControlled(chosen);
        _link.Connect([other]);
        await SettleAsync();
        AssertControlled(null);
        Push(ScreenEdge.Right);
        await SettleAsync();
        Assert.Empty(_notices);
        _controller.Enter(Net);
        await SettleAsync();
        AssertControlled(null);
        Assert.Equal([new StatusMessage(reason, "Tab")], _notices);
        Next();
        await SettleAsync();
        AssertControlled(null);
        Assert.Equal([new StatusMessage(reason, "Tab"), new StatusMessage(reason, "Tab")], _notices);
        _link.Connect([Blue, Net]);
        Push(ScreenEdge.Right);
        await SettleAsync();
        AssertControlled(chosen);
    }

    [Theory]
    [InlineData(DeviceWay.Bluetooth)]
    [InlineData(DeviceWay.Network)]
    [InlineData(DeviceWay.Automatic)]
    public async Task ADeviceThatIsAwayBothWaysNamesNoWay(DeviceWay way)
    {
        Join(ScreenEdge.Right, true, way);
        _controller.Enter(Net);
        Next();
        await SettleAsync();
        AssertControlled(null);
        Assert.Equal([MessageId.NoDevice], _notices.Select(notice => notice.Id));
    }

    [Theory]
    [InlineData("connected")]
    [InlineData("chosen")]
    [InlineData("separated")]
    [InlineData("away")]
    public async Task TheReasonEndsWhenItNoLongerHolds(string change)
    {
        var ended = new ConcurrentQueue<StatusMessage>();
        _controller.NoticeEnded += ended.Enqueue;
        Join(ScreenEdge.Right, true, DeviceWay.Bluetooth);
        _link.Connect([Net]);
        _controller.Enter(Net);
        await SettleAsync();
        Assert.Empty(ended);
        if (change == "connected") _link.Connect([Blue, Net]);
        else if (change == "chosen") _profiles.SetWay(Net, DeviceWay.Automatic);
        else if (change == "separated") _profiles.Separate(Net);
        else _link.Connect([]);
        await SettleAsync();
        Assert.Equal([new StatusMessage(MessageId.BluetoothWayMissing, "Tab")], ended);
    }

    [Fact]
    public async Task TheShortcutSkipsADeviceWhoseChosenWayIsNotConnected()
    {
        Join(ScreenEdge.Right, true, DeviceWay.Bluetooth);
        _profiles.Save(new DeviceProfile("CC:DD", "Other") { Approved = true });
        Connect(false, "ready", "CC:DD");
        _link.Connect([Net, "CC:DD"]);
        Next();
        await SettleAsync();
        Assert.Equal("CC:DD", _controller.Target);
    }

    [Theory]
    [InlineData(DeviceWay.Network, true, "off", MessageId.PhoneControlOff)]
    [InlineData(DeviceWay.Network, true, "locked", MessageId.PhoneLocked)]
    [InlineData(DeviceWay.Automatic, false, "off", MessageId.PhoneControlOff)]
    [InlineData(DeviceWay.Automatic, false, "locked", MessageId.PhoneLocked)]
    public async Task APushAtTheEdgeTellsWhyTheNetworkIsNotReady(DeviceWay way, bool isCalibrated, string state, MessageId expected)
    {
        Join(ScreenEdge.Right, isCalibrated, way);
        Connect(true, state);
        Push(ScreenEdge.Right);
        await SettleAsync();
        AssertControlled(null);
        Assert.Equal([new StatusMessage(expected, "Tab")], _notices);
    }

    [Fact]
    public async Task ALostWayThatIsNotInUseChangesNothing()
    {
        Join(ScreenEdge.Right, true, DeviceWay.Automatic);
        Connect(true, "ready");
        _controller.Enter(Net);
        await SettleAsync();
        _link.Connect([Blue]);
        await SettleAsync();
        AssertControlled(Blue);
    }

    [Theory]
    [InlineData(DeviceWay.Bluetooth, DeviceWay.Network, Blue)]
    [InlineData(DeviceWay.Network, DeviceWay.Bluetooth, Net)]
    public async Task TheWayDoesNotChangeDuringControl(DeviceWay before, DeviceWay after, string expected)
    {
        Join(ScreenEdge.Right, true, before);
        Connect(true, "ready");
        _controller.Enter(Net);
        await SettleAsync();
        _profiles.SetWay(Net, after);
        Rotate();
        await SettleAsync();
        AssertControlled(expected);
        Assert.Equal(before == DeviceWay.Bluetooth ? 1200 : 2000, _profiles.For(Blue)!.Width);
        _controller.ReturnLocal();
        await SettleAsync();
        _controller.Enter(Net);
        await SettleAsync();
        AssertControlled(expected == Blue ? Net : Blue);
    }

    [Theory]
    [InlineData(DeviceWay.Bluetooth, Blue)]
    [InlineData(DeviceWay.Network, Net)]
    public async Task SeparatingKeepsTheWayInUseUntilControlEnds(DeviceWay way, string expected)
    {
        Join(ScreenEdge.Right, true, way);
        Connect(true, "ready");
        _controller.Enter(Net);
        await SettleAsync();
        Assert.True(_profiles.Separate(Net));
        _controller.Router.Move(5, 5);
        await SettleAsync();
        AssertControlled(expected);
        Assert.All(_link.Sent, address => Assert.Equal(expected, address));
        _controller.ReturnLocal();
        await SettleAsync();
        Push(ScreenEdge.Right);
        await SettleAsync();
        Assert.Equal(Net, _controller.Target);
    }

    [Theory]
    [InlineData(DeviceWay.Bluetooth)]
    [InlineData(DeviceWay.Network)]
    public async Task RemovingDuringControlReturns(DeviceWay way)
    {
        Join(ScreenEdge.Right, true, way);
        Connect(true, "ready");
        _controller.Enter(Net);
        await SettleAsync();
        Assert.True(_profiles.Remove(Net));
        await SettleAsync();
        AssertControlled(null);
    }

    [Fact]
    public async Task WithoutAJoinBothEntriesWorkAsBefore()
    {
        _profiles.Save(new DeviceProfile(Blue, "Blue") { Approved = true, Width = 2000, Height = 1200, Monitor = "One", Edge = ScreenEdge.Left });
        _profiles.Save(new DeviceProfile(Net, "Tab") { Approved = true, Kind = DeviceKind.Phone, Monitor = "One", Edge = ScreenEdge.Right });
        Connect(true, "ready");
        Push(ScreenEdge.Left);
        await SettleAsync();
        Assert.Equal((Blue, "Blue"), (_controller.Target, _controller.TargetName));
        Next();
        await SettleAsync();
        Assert.Equal((Net, "Tab"), (_controller.Target, _controller.TargetName));
        Next();
        await SettleAsync();
        Assert.Null(_controller.Target);
        Push(ScreenEdge.Right);
        await SettleAsync();
        Assert.Equal(Net, _controller.Target);
    }

    [Theory]
    [InlineData("off", MessageId.PhoneControlOff)]
    [InlineData("resting", MessageId.PhoneControlOff)]
    [InlineData("locked", MessageId.PhoneLocked)]
    [InlineData("missing", MessageId.NetworkWayMissing)]
    [InlineData("refused", MessageId.PhoneRefused)]
    [InlineData("taken", MessageId.PhoneTakenBack)]
    public async Task EachPressThatEntersNoDeviceIsRefusedOnce(string cause, MessageId expected)
    {
        Join(ScreenEdge.Right, true, DeviceWay.Network);
        Arrange(cause);
        Next();
        await SettleAsync();
        Assert.Equal([new StatusMessage(expected, "Tab")], _refusals);
        Assert.Equal("refused False", _order.Last());
        Next();
        await SettleAsync();
        _controller.Enter(Net);
        await SettleAsync();
        Assert.Equal([expected, expected, expected], _refusals.Select(reason => reason.Id));
        Assert.Equal(3, _refusals.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.Equal("refused False", _order.Last());
        Assert.Equal(_notices, _refusals);
    }

    [Fact]
    public async Task TheShortcutWithoutADeviceIsRefusedEachTime()
    {
        Next();
        Next();
        await SettleAsync();
        Assert.Equal([new StatusMessage(MessageId.NoDevice), new StatusMessage(MessageId.NoDevice)], _refusals);
        Assert.NotSame(_refusals.First(), _refusals.Last());
    }

    [Theory]
    [InlineData("off")]
    [InlineData("locked")]
    [InlineData("missing")]
    [InlineData("refused")]
    [InlineData("taken")]
    [InlineData("failed")]
    public async Task APushAtTheEdgeIsNeverARefusedPress(string cause)
    {
        Join(ScreenEdge.Right, true, DeviceWay.Network);
        Arrange(cause);
        Push(ScreenEdge.Right);
        await SettleAsync();
        AssertControlled(null);
        Assert.Equal(cause != "missing", !_notices.IsEmpty);
        Assert.Empty(_refusals);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEntryThatFailsIsRefusedWithTheError(bool isShortcut)
    {
        Join(ScreenEdge.Right, true, DeviceWay.Network);
        Arrange("failed");
        if (isShortcut) Next();
        else _controller.Enter(Net);
        await SettleAsync();
        Assert.Equal([new StatusMessage(MessageId.ReturnedAfterError, "broken")], _refusals);
        Assert.Equal("refused False", _order.Last());
    }

    [Fact]
    public async Task ReturningAfterTheLastDeviceIsNoRefusal()
    {
        Join(ScreenEdge.Right, true, DeviceWay.Network);
        Connect(true, "ready");
        Next();
        await SettleAsync();
        AssertControlled(Net);
        Next();
        await SettleAsync();
        AssertControlled(null);
        Assert.Empty(_refusals);
    }

    [Fact]
    public async Task EnteringAnotherDeviceInsteadIsNoRefusal()
    {
        Join(ScreenEdge.Right, true, DeviceWay.Network);
        _profiles.Save(new DeviceProfile("CC:DD", "Other") { Approved = true });
        Connect(true, "locked", "CC:DD");
        Next();
        await SettleAsync();
        Assert.Equal("CC:DD", _controller.Target);
        Assert.Empty(_refusals);
    }

    [Fact]
    public async Task ANextDeviceThatRefusesIsToldAfterControlIsBack()
    {
        Join(ScreenEdge.Right, true, DeviceWay.Network);
        _profiles.Save(new DeviceProfile("CC:DD", "Other") { Approved = true });
        Connect(false, "ready", "CC:DD");
        _entrance.Result = EnterResult.Refused;
        Next();
        await SettleAsync();
        Assert.Equal("CC:DD", _controller.Target);
        Next();
        await SettleAsync();
        AssertControlled(null);
        Assert.Equal([new StatusMessage(MessageId.PhoneRefused, "Tab")], _refusals);
        Assert.Equal(["changed CC:DD", "changed pc:tab", "changed ", "refused False"], _order);
    }

    [Fact]
    public async Task ARefusalDoesNotCountForALaterEvent()
    {
        Join(ScreenEdge.Right, true, DeviceWay.Network);
        Arrange("off");
        Next();
        await SettleAsync();
        _controller.Enter("EE:FF");
        await SettleAsync();
        Assert.Equal([new StatusMessage(MessageId.PhoneControlOff, "Tab")], _refusals);
    }

    [Fact]
    public async Task APcThatRefusesIsTold()
    {
        _profiles.Save(new DeviceProfile(Net, "Desk") { Approved = true });
        _link.Connect([Net]);
        _entrance.Result = EnterResult.Refused;
        _controller.Enter(Net);
        await SettleAsync();
        Assert.Equal([new StatusMessage(MessageId.PcRefused, "Desk")], _refusals);
    }

    private void Arrange(string cause)
    {
        Connect(true, cause switch { "missing" => null, "refused" or "taken" or "failed" => "ready", _ => cause });
        _entrance.Result = cause switch { "refused" => EnterResult.Refused, "taken" => EnterResult.TakenBack, _ => EnterResult.Accepted };
        _entrance.IsBroken = cause == "failed";
    }

    private void Join(ScreenEdge edge, bool isCalibrated, DeviceWay way)
    {
        _profiles.Save(new DeviceProfile(Blue, "SM-X710") { Approved = true, Width = isCalibrated ? 2000 : 0, Height = isCalibrated ? 1200 : 0, Monitor = "One", Edge = edge });
        _profiles.Save(new DeviceProfile(Net, "Tab") { Approved = true, Kind = DeviceKind.Phone });
        Assert.True(_profiles.Join(Blue, Net));
        Assert.True(way == DeviceWay.Automatic || _profiles.SetWay(Net, way));
    }

    private void Connect(bool isBluetooth, string? state, params string[] others)
    {
        _entrance.State = state is null ? null : new(state, true);
        _link.Connect([.. isBluetooth ? new[] { Blue } : [], .. others, .. state is null ? Array.Empty<string>() : [Net]]);
    }

    private void AssertControlled(string? expected)
    {
        Assert.Equal(expected, _controller.Target);
        Assert.Equal(expected is null ? null : "Tab", _controller.TargetName);
        Assert.Equal(expected switch { null => null, Blue => DeviceWay.Bluetooth, _ => DeviceWay.Network }, _controller.WayInUse);
        Assert.Equal(expected is not null, _controller.Router.Remote);
    }

    private void Push(ScreenEdge edge) => _controller.LocalMoved(edge == ScreenEdge.Left ? -40 : 1960, 540);

    private void Next() => Shortcut(0x3A, 0x14);

    private void Rotate() => Shortcut(0x13, 0x52);

    private void Shortcut(int scan, int virtualKey)
    {
        _controller.Router.Key(0x1D, 0x11, true);
        _controller.Router.Key(0x38, 0x12, true);
        _controller.Router.Key(scan, virtualKey, true);
        _controller.Router.Key(scan, virtualKey, false);
        _controller.Router.Key(0x38, 0x12, false);
        _controller.Router.Key(0x1D, 0x11, false);
    }

    private async Task SettleAsync()
    {
        for (var turn = 0; turn < 2; turn++)
        {
            var locked = _controller.Locked;
            Shortcut(0x46, 0x91);
            await Limits.Until(() => _controller.Locked != locked);
        }
        while (_notices.Any(notice => notice.Id is MessageId.PointerLocked or MessageId.PointerUnlocked))
        {
            var others = _notices.Where(notice => notice.Id is not (MessageId.PointerLocked or MessageId.PointerUnlocked)).ToList();
            _notices.Clear();
            others.ForEach(_notices.Enqueue);
        }
    }

    private sealed class FakeLink : IHidLink
    {
        private volatile IReadOnlyList<RemoteDevice> _devices = [];

        public IReadOnlyList<RemoteDevice> Devices => _devices;
        public ConcurrentQueue<string> Sent { get; } = [];
        public event Action? DevicesChanged;

        public void Connect(IReadOnlyList<string> addresses)
        {
            _devices = addresses.Select(address => new RemoteDevice(address, address)).ToList();
            DevicesChanged?.Invoke();
        }

        public Task SendAsync(string address, byte reportId, byte[] report)
        {
            Sent.Enqueue(address);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeEntrance : IPcEntrance
    {
        public PhoneControl? State { get; set; }
        public EnterResult Result { get; set; } = EnterResult.Accepted;
        public bool IsBroken { get; set; }
        public ConcurrentQueue<string> Log { get; } = [];
        public event Action<string, double>? EdgeReached;
        public event Action<string>? TakenBack { add { } remove { } }
        public event Action<string>? Blocked { add { } remove { } }
        public event Action<string>? Unblocked { add { } remove { } }
        public event Action? StatesChanged { add { } remove { } }

        public PhoneControl? StateOf(string address) => address == Net ? State : null;

        public void PushBack(string address) => EdgeReached?.Invoke(address, 0.5);

        public Task<EnterResult> EnterAsync(string address, ScreenEdge? edge, double fraction)
        {
            Log.Enqueue($"enter {edge}");
            return IsBroken ? throw new IOException("broken") : Task.FromResult(Result);
        }

        public Task<WriteResult> WriteAsync(string address, string text) => Task.FromResult(WriteResult.Sent);

        public Task LeaveAsync(string address)
        {
            Log.Enqueue("leave");
            return Task.CompletedTask;
        }
    }
}
