using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Activity;

public sealed class ActivityRecorderTests : IDisposable
{
    private const string Blue = "AA:BB";
    private const string Tab = "pc:tab";
    private const string Desk = "pc:desk";
    private const string Stranger = "CC:DD";
    private readonly TestFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly FakePort _port = new();
    private readonly FakePhones _phones = new();
    private readonly DeviceProfileStore _profiles;
    private readonly DeviceLinks _link;
    private readonly ActivityLog _log;
    private readonly ActivityDevices _devices;
    private readonly ActivityRecorder _recorder;

    public ActivityRecorderTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ManagesThisPc = true, SendsFiles = true, ReceivesFiles = true });
        _profiles.Save(new DeviceProfile(Tab, "Tab") { Approved = true, Kind = DeviceKind.Phone });
        _profiles.Save(new DeviceProfile(Blue, "Tab blue") { Approved = true, Width = 100, Height = 100 });
        _link = new(_phones, _port);
        _log = new(_clock);
        _devices = new(_profiles);
        _recorder = new(_log, _devices, _profiles, _link, _clock);
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void KnownDevicesAreNotReportedAtTheStart()
    {
        _profiles.Update(Desk, saved => saved!.WithSpeed(2));
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void PairingAndRemovingAreListed()
    {
        _profiles.Update("pc:new", _ => new DeviceProfile("pc:new", "New").PairedAt("New", "10.0.0.7:4"));
        _profiles.Update("pc:new", saved => saved!.PairedAt("New", "10.0.0.8:4"));
        _profiles.Remove("pc:new");
        AssertListed("Removed New", "Paired New");
    }

    [Fact]
    public void AJoinedDeviceIsRemovedOnce()
    {
        _profiles.Join(Tab, Blue);
        _profiles.Remove(Tab);
        AssertListed("Removed Tab");
    }

    [Fact]
    public void EachChangedPermissionIsListed()
    {
        _profiles.Update(Desk, saved => saved!.WithControlsThisPc(true));
        _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false));
        Assert.Equal([(ActivityEvent.PermissionOff, DevicePermission.ManagesThisPc), (ActivityEvent.PermissionOn, DevicePermission.ControlsThisPc)],
            _log.Entries.Select(entry => (entry.Event, entry.Permission!.Value)));
    }

    [Fact]
    public void RemovingDoesNotListThePermissionsNorTheLostConnection()
    {
        _port.Connect(Desk, 4);
        _log.Clear();
        _profiles.Remove(Desk);
        _port.Disconnect(Desk);
        AssertListed("Removed Desk");
    }

    [Fact]
    public void ConnectionsOfAllowedDevicesAreListed()
    {
        _phones.Connect(Blue, Stranger);
        _phones.Connect(Blue, Stranger);
        _phones.Connect();
        AssertListed("Disconnected Tab blue", "Connected Tab blue");
    }

    [Fact]
    public void AllowingAConnectedDeviceIsNoNewConnection()
    {
        _phones.Connect(Stranger);
        _profiles.Update(Stranger, _ => new DeviceProfile(Stranger, "Phone").Approve());
        _phones.Connect(Stranger, Blue);
        _phones.Connect(Blue);
        AssertListed("Disconnected Phone", "Connected Tab blue", "Paired Phone");
    }

    [Fact]
    public void AJoinedDeviceIsConnectedOnceWhateverTheWay()
    {
        _profiles.Join(Tab, Blue);
        _phones.Connect(Blue);
        _port.Connect(Tab, 4);
        _phones.Connect();
        AssertListed("Connected Tab");
        _port.Disconnect(Tab);
        AssertListed("Disconnected Tab", "Connected Tab");
    }

    [Fact]
    public void JoiningAndSeparatingChangesNoConnection()
    {
        _phones.Connect(Blue);
        _port.Connect(Tab, 4);
        _log.Clear();
        _profiles.Join(Tab, Blue);
        _port.Connect(Tab, 4);
        _profiles.Separate(Tab);
        _port.Connect(Tab, 4);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void EarlierEntriesOfAJoinedPartBelongToTheOneDevice()
    {
        var blue = _devices.Of(Blue).Number;
        var tab = _devices.Of(Tab).Number;
        Assert.NotEqual(blue, tab);
        Assert.Equal(blue, _devices.NowOf(blue));
        _profiles.Join(Tab, Blue);
        Assert.Equal(tab, _devices.NowOf(blue));
        Assert.Equal(tab, _devices.Of(Blue).Number);
        Assert.Equal(999, _devices.NowOf(999));
    }

    [Theory]
    [InlineData("pc:0123", "0123")]
    [InlineData("EE:FF", "EE:FF")]
    public void AnAddressInPlaceOfANameIsNotListed(string address, string name)
    {
        _profiles.Update(address, _ => new DeviceProfile(address, name).Approve());
        Assert.Equal("", _log.Entries.Single().Device!.Name);
    }

    [Fact]
    public async Task OwnControlIsListedOnceItBegan()
    {
        var entrance = new Entrance();
        using var stop = new CancellationTokenSource();
        var controller = new SwitchController(_link, _profiles, () => new([new("One", 0, 0, 1920, 1080)]), (_, _) => { }, _ => Task.CompletedTask, pcs: entrance);
        _recorder.Watch(controller);
        var running = Task.Run(() => controller.RunAsync(stop.Token));
        _phones.Connect(Blue);
        _port.Connect(Desk, 4);
        _log.Clear();

        entrance.Result = EnterResult.Refused;
        controller.Enter(Desk);
        await Limits.Until(() => entrance.Left == 1 && controller.Target is null);
        entrance.Result = EnterResult.Accepted;
        controller.Enter(Desk);
        await Limits.Until(() => _log.Entries.Count == 1);
        controller.ReturnLocal();
        await Limits.Until(() => _log.Entries.Count == 2);
        controller.Enter(Blue);
        await Limits.Until(() => _log.Entries.Count == 3);
        AssertListed("ControlBegan Tab blue", "ControlEnded Desk", "ControlBegan Desk");
        await stop.CancelAsync();
        await running;
        Assert.Equal(ActivityEvent.ControlEnded, _log.Entries[0].Event);
    }

    [Fact]
    public async Task CommandsCarriedOutHereAreListed()
    {
        var machine = new FakeMachine();
        machine.Status = machine.Status with { CanSleep = true };
        using var managed = new ManagedPc(_port, _profiles, machine, _clock);
        _recorder.Watch(managed);
        managed.SetOn(true);
        _port.Connect(Desk, 4);
        _log.Clear();
        var request = 0;
        foreach (var (action, what) in new[]
                 {
                     ("mute", (ActivityEvent?)null), ("ring", ActivityEvent.RangHere), ("lock", ActivityEvent.LockedHere), ("sleep", ActivityEvent.SleptHere),
                     ("restart", ActivityEvent.RestartHere), ("cancel", null), ("shutDown", ActivityEvent.ShutDownHere), ("cancel", null)
                 })
        {
            _log.Clear();
            _clock.Advance(1);
            _port.Receive(Desk, PcMessageType.Manage, $$"""{"request":{{++request}},"action":"{{action}}"}""");
            if (action == "lock")
            {
                await Limits.Until(() => machine.Calls.Contains("lock"));
                await Task.Delay(50);
                Assert.Empty(_log.Entries);
                managed.SetLocked(true);
            }
            if (what is null)
            {
                await Task.Delay(100);
                Assert.Empty(_log.Entries);
                continue;
            }
            await Limits.Until(() => _log.Entries.Count == 1);
            Assert.Equal((what.Value, "Desk"), (_log.Entries[0].Event, _log.Entries[0].Device!.Name));
            await Task.Delay(50);
        }
    }

    [Fact]
    public async Task ACommandThatFailedOrWasNotAllowedIsNotListed()
    {
        var machine = new FakeMachine { Failure = new InvalidOperationException() };
        using var managed = new ManagedPc(_port, _profiles, machine, _clock);
        _recorder.Watch(managed);
        managed.SetOn(true);
        _port.Connect(Desk, 4);
        _port.Connect(Tab, 4);
        _log.Clear();
        _port.Receive(Desk, PcMessageType.Manage, """{"request":1,"action":"lock"}""");
        _port.Receive(Tab, PcMessageType.Manage, """{"request":1,"action":"lock"}""");
        await Task.Delay(200);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task ALockThatWindowsDoesNotConfirmIsNotListed()
    {
        var machine = new FakeMachine();
        using var managed = new ManagedPc(_port, _profiles, machine, _clock);
        _recorder.Watch(managed);
        managed.SetOn(true);
        _port.Connect(Desk, 4);
        _log.Clear();
        _port.Receive(Desk, PcMessageType.Manage, """{"request":1,"action":"lock"}""");
        await Limits.Until(() => machine.Calls.Contains("lock"));
        await Task.Delay(50);
        _clock.Advance(3);
        await Task.Delay(50);
        managed.SetLocked(true);
        await Task.Delay(50);
        _port.Receive(Desk, PcMessageType.Manage, """{"request":2,"action":"lock"}""");
        await Task.Delay(50);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task ACommandIsFirstAlsoWhenTheClockWasSetBack()
    {
        using var managed = new ManagedPc(_port, _profiles, new FakeMachine(), _clock);
        _recorder.Watch(managed);
        managed.SetOn(true);
        _clock.Jump(7200);
        _port.Connect(Desk, 4);
        _clock.Jump(-3600);
        _port.Receive(Desk, PcMessageType.Manage, """{"request":1,"action":"ring"}""");
        await Limits.Until(() => _log.Entries.Count == 2);
        AssertListed("RangHere Desk", "Connected Desk");
    }

    [Fact]
    public async Task ASleepIsListedWithTheTimeBeforeIt()
    {
        var machine = new FakeMachine();
        machine.Status = machine.Status with { CanSleep = true };
        using var managed = new ManagedPc(_port, _profiles, machine, _clock);
        _recorder.Watch(managed);
        managed.SetOn(true);
        _port.Connect(Desk, 4);
        _log.Clear();
        machine.BeforeCall = () => _clock.Jump(3600);
        _port.Receive(Desk, PcMessageType.Manage, """{"request":1,"action":"sleep"}""");
        await Limits.Until(() => _log.Entries.Count == 1);
        Assert.Equal(DateTimeOffset.UnixEpoch, _log.Entries[0].Time);
    }

    [Fact]
    public void CommandsSentAreListed()
    {
        using var manager = new PcManager(_port, _profiles, new FakeWake(_clock).Sender, _clock);
        _recorder.Watch(manager);
        manager.Send(Desk, ManageAction.Lock);
        manager.SetOn(true);
        _port.Connect(Desk, 4);
        _log.Clear();
        foreach (var action in new[] { ManageAction.Volume, ManageAction.Mute, ManageAction.Lock, ManageAction.Sleep, ManageAction.Ring, ManageAction.StopRing,
                     ManageAction.Restart, ManageAction.ShutDown, ManageAction.Cancel }) manager.Send(Desk, action, 5);
        AssertListed("RestartSent Desk", "RingSent Desk", "SleepSent Desk", "LockSent Desk");
    }

    [Fact]
    public async Task AnEndedTransferIsListedOnceAndCorrected()
    {
        using var files = new FileSharing(_port, _profiles, () => _folder.Path);
        _recorder.Watch(files);
        files.SetOn(true);
        _port.Connect(Desk, 4);
        _port.Receive(Desk, PcMessageType.FilesOn, "\u0001");
        _log.Clear();
        var path = Path.Combine(_folder.Path, "secret name.txt");
        await File.WriteAllTextAsync(path, "12345");
        Assert.True(files.Send(Desk, [path]));
        await Limits.Until(() => files.Exchanges.Single().State == FileExchangeState.Offered);
        Assert.Empty(_log.Entries);
        var id = "";
        while (id == "")
        {
            var sent = await _port.NextAsync();
            if (sent.Type == PcMessageType.Offer) id = System.Text.Json.JsonDocument.Parse(sent.Json).RootElement.GetProperty("id").GetString()!;
        }
        files.Cancel(files.Exchanges.Single().Number);
        var entry = _log.Entries.Single();
        Assert.Equal((ActivityEvent.FilesSendingCancelled, 1, 5L), (entry.Event, entry.Files, entry.Bytes));
        Assert.DoesNotContain("secret", $"{entry}");
        _port.Receive(Desk, PcMessageType.OfferState, $$"""{"id":"{{id}}","state":"done"}""");
        Assert.Equal(ActivityEvent.FilesSent, _log.Entries.Single().Event);
        files.Remove(files.Exchanges.Single().Number);
        _log.Clear();
        files.Shelve([path]);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task ATransferThatIsEndedByAWrongRequestIsListedAtOnce()
    {
        using var files = new FileSharing(_port, _profiles, () => _folder.Path);
        _recorder.Watch(files);
        files.SetOn(true);
        _port.Connect(Desk, 4);
        _port.Receive(Desk, PcMessageType.FilesOn, "\u0001");
        var path = Path.Combine(_folder.Path, "a.txt");
        await File.WriteAllTextAsync(path, "12345");
        files.Send(Desk, [path]);
        await Limits.Until(() => files.Exchanges.Single().State == FileExchangeState.Offered);
        var id = "";
        while (id == "")
        {
            var sent = await _port.NextAsync();
            if (sent.Type == PcMessageType.Offer) id = System.Text.Json.JsonDocument.Parse(sent.Json).RootElement.GetProperty("id").GetString()!;
        }
        _log.Clear();
        var isFree = false;
        files.Changed += () => isFree = Task.Run(() => files.Exchanges.Count).Wait(2000);
        using var link = _port.OpenFiles!(Desk, _ => Task.CompletedTask);
        link.Handle(new(PcMessageType.Read, new FileReadRequest(1, id, 0, 100, 5).Write()));
        await Limits.Until(() => _log.Entries.Count == 1);
        AssertListed("FilesSendingCancelled Desk");
        await Limits.Until(() => isFree);
    }

    [Theory]
    [InlineData(true, FileExchangeState.Done, ActivityEvent.FilesArrived)]
    [InlineData(true, FileExchangeState.Failed, ActivityEvent.FilesNotArrived)]
    [InlineData(true, FileExchangeState.Cancelled, ActivityEvent.FilesArrivalCancelled)]
    [InlineData(false, FileExchangeState.Done, ActivityEvent.FilesSent)]
    [InlineData(false, FileExchangeState.Failed, ActivityEvent.FilesNotSent)]
    [InlineData(false, FileExchangeState.Refused, ActivityEvent.FilesNotAccepted)]
    [InlineData(false, FileExchangeState.Cancelled, ActivityEvent.FilesSendingCancelled)]
    public void EveryEndOfATransferHasItsEvent(bool isIncoming, FileExchangeState state, ActivityEvent what) =>
        Assert.Equal(what, ActivityRecorder.EventOf(isIncoming, state));

    [Fact]
    public void ALinkIsListedWhenItIsMadeReplacedAndEnds()
    {
        using var share = new QuickShare(() => Texts.For("en"), () => [new("127.0.0.1", "Home", true)], _clock);
        _recorder.Watch(share);
        share.ShareText(" ");
        Assert.Empty(_log.Entries);
        share.ShareText("secret words");
        var path = Path.Combine(_folder.Path, "a.txt");
        File.WriteAllText(path, "12345");
        share.ShareFiles([path]);
        share.Stop();
        share.Stop();
        Assert.Equal([(ActivityEvent.LinkEnded, null), (ActivityEvent.LinkMade, 1), (ActivityEvent.LinkEnded, null), (ActivityEvent.LinkMade, null)],
            _log.Entries.Select(entry => (entry.Event, entry.Files)));
        Assert.All(_log.Entries, entry => Assert.Null(entry.Device));
        share.ShareText("again");
        _log.Clear();
        _clock.Advance(600);
        Assert.Equal(ActivityEvent.LinkEnded, _log.Entries.Single().Event);
    }

    [Fact]
    public void AnOpenLinkIsListedOnceWhateverChanges()
    {
        IReadOnlyList<ShareNetwork> networks = [new("127.0.0.1", "Home", true)];
        using var share = new QuickShare(() => Texts.For("en"), () => networks, _clock);
        _recorder.Watch(share);
        share.ShareText("words");
        share.ShareText(" ");
        share.RefreshNetworks();
        Assert.Equal([ActivityEvent.LinkMade], _log.Entries.Select(entry => entry.Event));
        networks = [];
        share.RefreshNetworks();
        share.ShareText("more words");
        Assert.Equal([ActivityEvent.LinkEnded, ActivityEvent.LinkMade], _log.Entries.Select(entry => entry.Event));
    }

    [Fact]
    public void ALinkThatIsGoneBeforeItIsSeenLeavesNoOpenEntry()
    {
        using var share = new QuickShare(() => Texts.For("en"), () => [new("127.0.0.1", "Home", true)], _clock);
        var stops = true;
        share.Changed += () =>
        {
            if (!stops) return;
            stops = false;
            share.Stop();
        };
        _recorder.Watch(share);
        share.ShareText("words");
        Assert.Empty(_log.Entries);
        share.ShareText("words");
        Assert.Equal(ActivityEvent.LinkMade, _log.Entries.Single().Event);
    }

    [Fact]
    public void ADevicePairedWhileTheSavedOnesCouldNotBeReadIsListedAlone()
    {
        DeviceProfileStore late;
        using (new FileStream(Path.Combine(_folder.Path, "devices.json"), FileMode.Open, FileAccess.Read, FileShare.None)) late = _folder.Profiles();
        Assert.False(late.IsLoaded);
        var log = new ActivityLog(_clock);
        _ = new ActivityRecorder(log, new(late), late, _link, _clock);
        late.Update("pc:new", _ => new DeviceProfile("pc:new", "New").PairedAt("New", "10.0.0.7:4"));
        Assert.Equal((ActivityEvent.Paired, "New"), (log.Entries.Single().Event, log.Entries.Single().Device!.Name));
        late.Update(Desk, saved => saved!.WithSpeed(2));
        Assert.Single(log.Entries);
    }

    [Fact]
    public async Task BeingControlledIsListed()
    {
        _profiles.Update(Desk, saved => saved!.WithControlsThisPc(true));
        using var remote = new RemoteControl(_port, _profiles, () => new([new("One", 0, 0, 1920, 1080)]), new StillPlayer(), _ => true);
        _recorder.Watch(remote);
        _port.Connect(Desk, 4);
        _log.Clear();
        _port.Receive(Desk, PcMessageType.Enter, """{"fraction":0.5}""");
        await Limits.Until(() => _log.Entries.Count == 1);
        _port.Receive(Desk, PcMessageType.Leave, "");
        AssertListed("ControlledEnded Desk", "ControlledBegan Desk");
    }

    [Fact]
    public async Task ALongerUseByAPhoneIsOneStartAndOneEnd()
    {
        using var phone = new ControllingPhone(this);
        for (var part = 0; part < 4; part++)
        {
            await phone.EnterAsync();
            _clock.Advance(20);
            await phone.LeaveAsync();
            _clock.Advance(599);
        }
        AssertListed("ControlledBegan Tab");
        _clock.Advance(1);
        AssertListed("ControlledEnded Tab", "ControlledBegan Tab");
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(3 * 619 + 20), _log.Entries[0].Time);
        await phone.EnterAsync();
        AssertListed("ControlledBegan Tab", "ControlledEnded Tab", "ControlledBegan Tab");
        _clock.Advance(3600);
        Assert.Equal(3, _log.Entries.Count);
    }

    [Theory]
    [InlineData("stop", false, "ControlledEnded Tab", "ControlledBegan Tab")]
    [InlineData("stop", true, "ControlledEnded Tab", "ControlledBegan Tab")]
    [InlineData("permission", false, "PermissionOff Tab", "ControlledEnded Tab", "ControlledBegan Tab")]
    [InlineData("permission", true, "PermissionOff Tab", "ControlledEnded Tab", "ControlledBegan Tab")]
    [InlineData("connection", false, "Disconnected Tab", "ControlledEnded Tab", "ControlledBegan Tab")]
    [InlineData("connection", true, "Disconnected Tab", "ControlledEnded Tab", "ControlledBegan Tab")]
    public async Task AStopALostPermissionAndALostConnectionEndTheUseAtOnce(string way, bool isAway, params string[] entries)
    {
        using var phone = new ControllingPhone(this);
        await phone.EnterAsync();
        _clock.Advance(20);
        if (isAway)
        {
            await phone.LeaveAsync();
            _clock.Advance(30);
        }
        if (way == "stop") phone.Remote.Stop(Tab);
        else if (way == "permission") _profiles.Update(Tab, saved => saved!.WithControlsThisPc(false));
        else _port.Disconnect(Tab);
        AssertListed(entries);
        Assert.Equal(20, _log.Entries.Single(entry => entry.Event == ActivityEvent.ControlledEnded).Time.ToUnixTimeSeconds());
        _clock.Advance(3600);
        Assert.Equal(entries.Length, _log.Entries.Count);
    }

    [Fact]
    public async Task AnotherPcInBetweenDoesNotEndTheUseByThePhone()
    {
        _profiles.Update(Desk, saved => saved!.WithControlsThisPc(true));
        _port.Connect(Desk, 4);
        using var phone = new ControllingPhone(this);
        await phone.EnterAsync();
        await phone.LeaveAsync();
        _port.Receive(Desk, PcMessageType.Enter, """{"fraction":0.5}""");
        await phone.IsControlledByAsync(Desk);
        _port.Receive(Desk, PcMessageType.Leave, "");
        await phone.IsControlledByAsync(null);
        _clock.Advance(20);
        await phone.EnterAsync();
        AssertListed("ControlledEnded Desk", "ControlledBegan Desk", "ControlledBegan Tab");
    }

    private void AssertListed(params string[] entries) => Assert.Equal(entries, _log.Entries.Select(entry => $"{entry.Event} {entry.Device?.Name}"));

    private sealed class ControllingPhone : IDisposable
    {
        private readonly ActivityRecorderTests _test;
        private volatile string? _controller;

        public ControllingPhone(ActivityRecorderTests test)
        {
            _test = test;
            test._profiles.Update(Tab, saved => saved!.WithControlsThisPc(true));
            Remote = new(test._port, test._profiles, () => new([new("One", 0, 0, 1920, 1080)]), new StillPlayer(), _ => true, test._clock);
            test._recorder.Watch(Remote);
            Remote.Changed += () => _controller = Remote.Controller;
            test._port.Connect(Tab, 4);
            test._log.Clear();
        }

        public RemoteControl Remote { get; }

        public Task EnterAsync()
        {
            _test._port.Receive(Tab, PcMessageType.Enter, "{}");
            return IsControlledByAsync(Tab);
        }

        public Task LeaveAsync()
        {
            _test._port.Receive(Tab, PcMessageType.Leave, "");
            return IsControlledByAsync(null);
        }

        public Task IsControlledByAsync(string? address) => Limits.Until(() => _controller == address);

        public void Dispose() => Remote.Dispose();
    }

    private sealed class FakePhones : IHidLink
    {
        private volatile IReadOnlyList<RemoteDevice> _devices = [];

        public IReadOnlyList<RemoteDevice> Devices => _devices;
        public event Action? DevicesChanged;

        public void Connect(params string[] addresses)
        {
            _devices = addresses.Select(address => new RemoteDevice(address, address)).ToList();
            DevicesChanged?.Invoke();
        }

        public Task SendAsync(string address, byte reportId, byte[] report) => Task.CompletedTask;
    }

    private sealed class Entrance : IPcEntrance
    {
        private int _left;

        public EnterResult Result { get; set; } = EnterResult.Accepted;
        public int Left => Volatile.Read(ref _left);
        public event Action<string, double>? EdgeReached { add { } remove { } }
        public event Action<string>? TakenBack { add { } remove { } }
        public event Action<string>? Blocked { add { } remove { } }
        public event Action<string>? Unblocked { add { } remove { } }
        public event Action? StatesChanged { add { } remove { } }

        public PhoneControl? StateOf(string address) => null;
        public Task<EnterResult> EnterAsync(string address, ScreenEdge? edge, double fraction) => Task.FromResult(Result);
        public Task<WriteResult> WriteAsync(string address, string text) => Task.FromResult(WriteResult.Sent);

        public Task LeaveAsync(string address)
        {
            Interlocked.Increment(ref _left);
            return Task.CompletedTask;
        }
    }
}
