using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class PhoneRemoteTests : IDisposable
{
    private const string Phone = "pc:phone";
    private const string Other = "pc:other-phone";
    private const string Desk = "pc:desk";
    private const string Ready = """{"state":"ready","typing":true}""";
    private const string Locked = """{"state":"locked","typing":true}""";
    private const string Off = """{"state":"off","typing":false}""";
    private const string Yes = "\u0001";
    private const string No = "\0";
    private static readonly byte[] KeyA = [1, .. Hid.Keyboard(Modifiers.None, 0x04)];
    private static readonly byte[] CtrlC = [1, .. Hid.Keyboard(Modifiers.LeftCtrl, 0x06)];
    private static readonly byte[] NoKey = [1, .. Hid.Keyboard(Modifiers.None)];
    private static readonly byte[] LeftDown = [2, .. Hid.Mouse(MouseButtons.Left, 0, 0)];
    private readonly TestFolder _folder = new();
    private readonly FakePort _port = new();
    private readonly ManualClock _clock = new();
    private readonly RecordingPlayer _player = new();
    private readonly DeviceProfileStore _profiles;
    private readonly RemoteControl _remote;
    private readonly ConcurrentQueue<StatusMessage> _notices = [];
    private readonly ConcurrentQueue<string> _announced = [];
    private volatile bool _isFree = true;
    private Action _beforeRefresh = () => { };

    public PhoneRemoteTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone, ControlsThisPc = true });
        _profiles.Changed += () => _beforeRefresh();
        _remote = new(_port, _profiles, () => new([new("One", 0, 0, 1920, 1080)]), _player, _ => _isFree, _clock);
        _remote.Notice += _notices.Enqueue;
        _remote.PhoneStarted += _announced.Enqueue;
    }

    public void Dispose()
    {
        _remote.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task TheStateIsToldAtTheStartOfEachSessionAndAtEachChange()
    {
        _profiles.Update(Phone, saved => saved!.WithControlsThisPc(false));
        _port.Connect(Phone, 4);
        await HearsAsync(PcMessageType.ControlState, Off);
        _profiles.Update(Phone, saved => saved!.WithControlsThisPc(true));
        await HearsAsync(PcMessageType.ControlState, Ready);
        _profiles.Update(Phone, saved => saved!.WithSpeed(2));
        _remote.SetLocked(true);
        await HearsAsync(PcMessageType.ControlState, Locked);
        _remote.SetLocked(true);
        _remote.SetLocked(false);
        await HearsAsync(PcMessageType.ControlState, Ready);
        _port.Connect(Phone, 4);
        await HearsAsync(PcMessageType.ControlState, Ready);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task APcAndABluetoothDeviceHearNoState()
    {
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ControlsThisPc = true });
        _profiles.Save(new DeviceProfile("AA:BB", "Tablet") { Approved = true, Kind = DeviceKind.Phone, ControlsThisPc = true });
        _port.Connect(Desk, 4);
        _port.Connect("AA:BB", 4);
        _remote.SetLocked(true);
        _remote.SetLocked(false);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task AnEdgeIsIgnoredAndThePointerStaysAndLeavingAtAnEdgeIsNotTold()
    {
        await ConnectAsync();
        _port.Receive(Phone, PcMessageType.Enter, """{"edge":0,"fraction":0.9}""");
        await HearsAsync(PcMessageType.EnterReply, Yes);
        Assert.Equal((500, 500), _player.Cursor);
        for (var turn = 0; turn < 10; turn++) Report([2, .. Hid.Mouse(MouseButtons.None, -400, 0)]);
        await Limits.Until(() => _player.Cursor == (0, 500));
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task MovementStartsWhereThePointerIs()
    {
        await EnterAsync();
        _player.Cursor = (100, 200);
        Report([2, .. Hid.Mouse(MouseButtons.None, -12, 3)]);
        await Limits.Until(() => _player.Cursor == (88, 203));
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("lock")]
    [InlineData("stop")]
    [InlineData("busy")]
    public async Task EnterIsRefused(string reason)
    {
        await ConnectAsync();
        if (reason == "permission") _profiles.Update(Phone, saved => saved!.WithControlsThisPc(false));
        if (reason == "lock") _remote.SetLocked(true);
        if (reason == "stop") _remote.Stop(Phone);
        if (reason == "busy") _isFree = false;
        if (reason != "busy") Assert.Equal(PcMessageType.ControlState, (await _port.NextAsync()).Type);
        Enter();
        await HearsAsync(PcMessageType.EnterReply, No);
        Assert.Null(_remote.Controller);
        Report(KeyA);
        Write("secret");
        await _port.StaysSilentAsync();
        Assert.Empty(_player.Calls);
    }

    [Fact]
    public async Task OnlyOneDeviceControlsAndTheStateStaysReady()
    {
        await EnterAsync();
        _profiles.Save(new DeviceProfile(Other, "Other") { Approved = true, Kind = DeviceKind.Phone, ControlsThisPc = true });
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ControlsThisPc = true });
        _port.Connect(Other, 4);
        Assert.Equal((Other, PcMessageType.ControlState, Ready), await _port.NextAsync());
        _port.Connect(Desk, 4);
        _port.Receive(Other, PcMessageType.Enter, """{"fraction":0}""");
        Assert.Equal((Other, PcMessageType.EnterReply, No), await _port.NextAsync());
        _port.Receive(Desk, PcMessageType.Enter, """{"fraction":0}""");
        Assert.Equal((Desk, PcMessageType.EnterReply, No), await _port.NextAsync());
        Assert.Equal(Phone, _remote.Controller);
    }

    [Fact]
    public async Task AnEnterWithinOneSecondOfTheOneBeforeIsRefused()
    {
        await EnterAsync();
        Leave();
        await Limits.Until(() => _remote.Controller is null);
        _clock.Advance(0.999);
        Enter();
        await HearsAsync(PcMessageType.EnterReply, No);
        _clock.Advance(0.999);
        Enter();
        await HearsAsync(PcMessageType.EnterReply, No);
        _clock.Advance(1);
        Enter();
        await HearsAsync(PcMessageType.EnterReply, Yes);
    }

    [Fact]
    public async Task ARefusedEnterEndsTheControlThatRunsAndReleasesTheHeldKey()
    {
        await EnterAsync();
        Report(KeyA);
        await Limits.Until(() => _player.Calls.Count == 1);
        _clock.Advance(0.999);
        Enter();
        await HearsAsync(PcMessageType.EnterReply, No);
        await Limits.Until(() => _remote.Controller is null);
        Assert.Equal(["vk 41 down", "vk 41 up"], _player.Calls);
        Assert.Equal([true, false], _port.Controls);
    }

    [Fact]
    public async Task APcPressesKeysByPositionAlsoAfterAPhone()
    {
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ControlsThisPc = true });
        await EnterAsync();
        Report(KeyA);
        Leave();
        await Limits.Until(() => _remote.Controller is null);
        Assert.Equal(["vk 41 down", "vk 41 up"], _player.Calls);
        _player.Forget();
        _port.Connect(Desk, 4);
        _port.Receive(Desk, PcMessageType.Enter, """{"fraction":0}""");
        Assert.Equal((Desk, PcMessageType.EnterReply, Yes), await _port.NextAsync());
        _port.Receive(Desk, PcMessageType.Report, KeyA);
        Assert.Equal(["key 1e down"], _player.Calls);
    }

    [Fact]
    public async Task AReportBeforeTheChangeOfTheKindIsHandledIsNotPlayed()
    {
        await EnterAsync();
        _beforeRefresh = () => Report(CtrlC);
        _profiles.Update(Phone, saved => saved! with { Kind = DeviceKind.Pc });
        await HearsAsync(PcMessageType.TakeBack, "");
        await Limits.Until(() => _remote.Controller is null);
        Assert.Empty(_player.Calls);
    }

    [Fact]
    public async Task WhatArrivedBeforeLeaveIsPlayedInOrderAndThenEverythingIsReleased()
    {
        await EnterAsync();
        using var hold = Hold();
        Report(CtrlC);
        Write("one");
        Report(NoKey);
        Write("two\n");
        Report(LeftDown);
        Report(KeyA);
        Leave();
        Report(NoKey);
        Write("late");
        Assert.Equal(Phone, _remote.Controller);
        hold.Set();
        await Limits.Until(() => _remote.Controller is null);
        Assert.Equal(["key 1d down", "vk 43 down", "text one", "vk 43 up", "key 1d up", "text two", "key 2a down", "key 1c down", "key 1c up", "key 2a up",
            "Left down", "vk 41 down", "vk 41 up", "Left up"], _player.Calls);
        await Limits.Until(() => _port.Controls.SequenceEqual([true, false]));
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task ANewEnterIsPlayedAfterTheRestOfTheControlBefore()
    {
        await EnterAsync();
        using var hold = Hold();
        Report(KeyA);
        Leave();
        _clock.Advance(1);
        Enter();
        await HearsAsync(PcMessageType.EnterReply, Yes);
        Write("next");
        hold.Set();
        await Limits.Until(() => _player.Typed == "next");
        Assert.Equal(["vk 41 down", "vk 41 up", "text next"], _player.Calls);
        Assert.Equal(Phone, _remote.Controller);
        Assert.Equal([true, false, true], _port.Controls);
        Leave();
        await Limits.Until(() => _remote.Controller is null);
        Assert.Equal([true, false, true, false], _port.Controls);
    }

    [Fact]
    public async Task OtherDevicesWaitUntilTheRestIsPlayed()
    {
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ControlsThisPc = true });
        await EnterAsync();
        _port.Connect(Desk, 4);
        using var hold = Hold();
        Report(KeyA);
        Leave();
        _port.Receive(Desk, PcMessageType.Enter, """{"fraction":0}""");
        Assert.Equal((Desk, PcMessageType.EnterReply, No), await _port.NextAsync());
        hold.Set();
        await Limits.Until(() => _remote.Controller is null);
        _port.Receive(Desk, PcMessageType.Enter, """{"fraction":0}""");
        Assert.Equal((Desk, PcMessageType.EnterReply, Yes), await _port.NextAsync());
    }

    [Theory]
    [InlineData("stop", true)]
    [InlineData("reclaim", true)]
    [InlineData("take back", true)]
    [InlineData("lock", true)]
    [InlineData("permission", true)]
    [InlineData("kind", true)]
    [InlineData("dispose", true)]
    [InlineData("lost", false)]
    public async Task EveryOtherEndDropsTheRestAndReleasesKeysAndButtons(string way, bool tells)
    {
        await EnterAsync();
        Report(LeftDown);
        Report(CtrlC);
        await Limits.Until(() => _player.Calls.Count == 3);
        var typed = new string('x', 5000);
        using var hold = new ManualResetEventSlim();
        using var isTyping = new ManualResetEventSlim();
        _player.BeforeCall = () =>
        {
            isTyping.Set();
            hold.Wait(Limits.Wait);
        };
        Write(typed);
        Assert.True(isTyping.Wait(Limits.Wait));
        var isEnding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeControl = () => isEnding.TrySetResult();
        var ending = Task.Run(() => End(way));
        await isEnding.Task.WaitAsync(Limits.Wait);
        if (tells) await HearsAsync(PcMessageType.TakeBack, "");
        _player.BeforeCall = () => { };
        hold.Set();
        await ending.WaitAsync(Limits.Wait);
        await Limits.Until(() => _remote.Controller is null);
        await Task.Delay(50);
        Assert.Empty(_player.Held());
        Assert.InRange(_player.Typed.Length, 0, 4999);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClosingWaitsUntilTakeBackHasLeft(bool isEndedBefore)
    {
        await EnterAsync();
        var hasLeft = false;
        _port.BeforeSend = async type =>
        {
            if (type != PcMessageType.TakeBack) return;
            await Task.Delay(200);
            hasLeft = true;
        };
        if (isEndedBefore) _remote.TakeBack();
        _remote.Dispose();
        Assert.True(hasLeft);
    }

    [Fact]
    public async Task ClosingDoesNotWaitForeverForTakeBack()
    {
        await EnterAsync();
        Report(KeyA);
        await Limits.Until(() => _player.Held().Count == 1);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = type => type == PcMessageType.TakeBack ? held.Task : Task.CompletedTask;
        var closing = Task.Run(_remote.Dispose);
        await Limits.Until(() => _remote.Controller is null);
        Assert.Empty(_player.Held());
        try
        {
            await closing.WaitAsync(Limits.Wait);
        }
        finally
        {
            held.SetResult();
        }
    }

    [Theory]
    [InlineData("stop", Off)]
    [InlineData("lock", Locked)]
    [InlineData("permission", Off)]
    public async Task TakeBackComesBeforeTheNewState(string way, string state)
    {
        await EnterAsync();
        End(way);
        await HearsAsync(PcMessageType.TakeBack, "");
        await HearsAsync(PcMessageType.ControlState, state);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task TakeBackComesFirstAlsoWhenThePermissionChangesWhileAnotherPhoneIsTold()
    {
        _profiles.Save(new DeviceProfile(Other, "Other") { Approved = true, Kind = DeviceKind.Phone, ControlsThisPc = true });
        _port.Connect(Other, 4);
        await HearsAsync(PcMessageType.ControlState, Ready);
        await EnterAsync();
        Task? changing = null;
        _port.BeforeSend = _ =>
        {
            if (changing is not null) return Task.CompletedTask;
            changing = Task.Run(() => End("permission"));
            Assert.True(SpinWait.SpinUntil(() => !_profiles.For(Phone)!.ControlsThisPc, Limits.Wait));
            return Task.CompletedTask;
        };
        _profiles.Update(Other, saved => saved!.WithControlsThisPc(false));
        await changing!.WaitAsync(Limits.Wait);
        Assert.Equal((Other, PcMessageType.ControlState, Off), await _port.NextAsync());
        Assert.Equal((Phone, PcMessageType.TakeBack, ""), await _port.NextAsync());
        Assert.Equal((Phone, PcMessageType.ControlState, Off), await _port.NextAsync());
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task TakeBackComesFirstAlsoWhenAnotherPhoneConnectsBeforeTheChangeIsHandled()
    {
        _profiles.Save(new DeviceProfile(Other, "Other") { Approved = true, Kind = DeviceKind.Phone, ControlsThisPc = true });
        await EnterAsync();
        _beforeRefresh = () => _port.Connect(Other, 4);
        End("permission");
        Assert.Equal((Other, PcMessageType.ControlState, Ready), await _port.NextAsync());
        Assert.Equal((Phone, PcMessageType.TakeBack, ""), await _port.NextAsync());
        Assert.Equal((Phone, PcMessageType.ControlState, Off), await _port.NextAsync());
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task AStopLastsUntilTheUserAllowsAgain()
    {
        await EnterAsync();
        _remote.Reclaim();
        Assert.True(_folder.Profiles().For(Phone) is { ControlsThisPc: true, ControlStopped: true, MayControlThisPc: false });
        await HearsAsync(PcMessageType.TakeBack, "");
        await HearsAsync(PcMessageType.ControlState, Off);
        _port.Connect(Phone, 4);
        await HearsAsync(PcMessageType.ControlState, Off);
        _profiles.Update(Phone, saved => saved!.AllowedAgain());
        await HearsAsync(PcMessageType.ControlState, Ready);
        Assert.False(_folder.Profiles().For(Phone)!.ControlStopped);
    }

    [Theory]
    [InlineData(Phone, DeviceKind.Phone)]
    [InlineData(Desk, DeviceKind.Pc)]
    public async Task ThePcIsGuardedDuringControlAndForAMinuteAfter(string address, DeviceKind kind)
    {
        _profiles.Save(new DeviceProfile(address, "Device") { Approved = true, Kind = kind, ControlsThisPc = true });
        _port.Connect(address, 4);
        Assert.False(_remote.IsGuarded);
        _port.Receive(address, PcMessageType.Enter, """{"fraction":0}""");
        await Limits.Until(() => _remote.Controller == address);
        _clock.Advance(3600);
        Assert.True(_remote.IsGuarded);
        _remote.TakeBack();
        await Limits.Until(() => _remote.Controller is null);
        _clock.Advance(59);
        Assert.True(_remote.IsGuarded);
        _clock.Advance(1);
        Assert.False(_remote.IsGuarded);
    }

    [Fact]
    public async Task WhenThePcStartsToControlADeviceThePhoneIsNotStopped()
    {
        await EnterAsync();
        _remote.TakeBack();
        await HearsAsync(PcMessageType.TakeBack, "");
        Assert.True(_profiles.For(Phone)!.MayControlThisPc);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task ThePcsOwnMouseGoesOnAndDoesNotEndControl()
    {
        await EnterAsync();
        for (var x = 0; x < 500; x += 10) Assert.False(_remote.LocalMoved(x, 0));
        await _port.StaysSilentAsync();
        Assert.Equal(Phone, _remote.Controller);
        Assert.True(_remote.IsControlledByPhone);
    }

    [Fact]
    public async Task APcStillLosesControlToTheMouseAndIsNotStopped()
    {
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ControlsThisPc = true });
        _port.Connect(Desk, 4);
        _port.Receive(Desk, PcMessageType.Enter, """{"fraction":0}""");
        await HearsAsync(PcMessageType.EnterReply, Yes);
        Assert.False(_remote.IsControlledByPhone);
        Assert.True(_remote.LocalMoved(510, 500));
        Assert.True(_remote.LocalMoved(521, 500));
        await HearsAsync(PcMessageType.TakeBack, "");
        Assert.True(_profiles.For(Desk)!.MayControlThisPc);
        Assert.Null(_remote.PhoneToStop);
    }

    [Fact]
    public async Task LockingDoesNotEndControlByAPc()
    {
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ControlsThisPc = true });
        _port.Connect(Desk, 4);
        _port.Receive(Desk, PcMessageType.Enter, """{"fraction":0}""");
        await HearsAsync(PcMessageType.EnterReply, Yes);
        _remote.SetLocked(true);
        await _port.StaysSilentAsync();
        Assert.Equal(Desk, _remote.Controller);
    }

    [Fact]
    public async Task MoreThan2000MessagesInOneSecondStopThePhone()
    {
        await EnterAsync();
        for (var count = 0; count < 1999; count++) Report([2, .. Hid.Mouse(MouseButtons.None, 1, 0)]);
        Assert.Equal(Phone, _remote.Controller);
        Report([2, .. Hid.Mouse(MouseButtons.None, 1, 0)]);
        await StoppedByFloodAsync();
        await HearsAsync(PcMessageType.TakeBack, "");
        await HearsAsync(PcMessageType.ControlState, Off);
        for (var count = 0; count < 3000; count++) Leave();
        Assert.Single(_notices);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task ThePaceOfAPhoneThatFollowsTheRulesIsAccepted()
    {
        await EnterAsync();
        for (var second = 0; second < 3; second++)
        {
            for (var count = 0; count < 1000; count++) Report([2, .. Hid.Mouse(MouseButtons.None, 1, 0)]);
            _clock.Advance(1);
        }
        Assert.Equal(Phone, _remote.Controller);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task AFloodWithoutControlStopsThePhoneToo()
    {
        await ConnectAsync();
        for (var count = 0; count < 2001; count++) Leave();
        await StoppedByFloodAsync();
        await HearsAsync(PcMessageType.ControlState, Off);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task APhoneWithoutPermissionThatFloodsIsOnlyIgnored()
    {
        _profiles.Update(Phone, saved => saved!.WithControlsThisPc(false));
        _port.Connect(Phone, 4);
        await HearsAsync(PcMessageType.ControlState, Off);
        for (var count = 0; count < 3000; count++) Write("x");
        Assert.Empty(_notices);
        Assert.False(_profiles.For(Phone)!.ControlStopped);
    }

    [Fact]
    public async Task MoreTextThanCanWaitStopsThePhoneAndIsDropped()
    {
        await EnterAsync();
        using var hold = Hold();
        Write(new string('a', 5000));
        Write(new string('b', 5000));
        Assert.Equal(Phone, _remote.Controller);
        await Task.Run(() =>
        {
            Task.Delay(50).ContinueWith(_ => hold.Set());
            Write(new string('c', 5000));
        });
        await StoppedByFloodAsync();
        Assert.DoesNotContain('c', _player.Typed);
    }

    [Fact]
    public async Task TheRateReaches1000ChangesAnd5000UnitsPerSecond()
    {
        await EnterAsync();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Write(new string('a', 5000));
        for (var count = 0; count < 500; count++)
        {
            Report(KeyA);
            Report(NoKey);
        }
        await Limits.Until(() => _player.Calls.Count(call => call.StartsWith("vk", StringComparison.Ordinal)) == 1000);
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 1);
        Assert.Equal(5000, _player.Typed.Length);
    }

    [Fact]
    public async Task BlockedIsToldAfterTheReplyAndAgainInTheNextControl()
    {
        _player.IsBlocked = true;
        await EnterAsync();
        await HearsAsync(PcMessageType.Blocked, Yes);
        Leave();
        await Limits.Until(() => _remote.Controller is null);
        _clock.Advance(1);
        Enter();
        await HearsAsync(PcMessageType.EnterReply, Yes);
        await HearsAsync(PcMessageType.Blocked, Yes);
        _player.IsBlocked = false;
        await HearsAsync(PcMessageType.Blocked, No);
        Assert.Equal(Phone, _remote.Controller);
    }

    [Fact]
    public async Task ThePhoneCanBeStoppedFor10MinutesAfterItsLastControl()
    {
        await EnterAsync();
        Assert.Equal(Phone, _remote.PhoneToStop);
        Leave();
        await Limits.Until(() => _remote.Controller is null);
        var changes = 0;
        _remote.Changed += () => Interlocked.Increment(ref changes);
        _clock.Advance(599);
        Assert.Equal(Phone, _remote.PhoneToStop);
        _clock.Advance(1);
        Assert.Null(_remote.PhoneToStop);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task AStoppedOrRemovedPhoneIsNotOfferedAnyMore()
    {
        await EnterAsync();
        Leave();
        await Limits.Until(() => _remote.Controller is null);
        _remote.Stop(Phone);
        Assert.Null(_remote.PhoneToStop);
        _profiles.Update(Phone, saved => saved!.AllowedAgain());
        _profiles.Remove(Phone);
        Assert.Null(_remote.PhoneToStop);
    }

    [Fact]
    public async Task TheFirstControlOfASessionIsAnnouncedAndTheOneAfter10MinutesWithoutControl()
    {
        await EnterAsync();
        Assert.Equal([Phone], _announced);
        await AgainAsync(599);
        Assert.Single(_announced);
        await AgainAsync(600);
        Assert.Equal(2, _announced.Count);
        Leave();
        await Limits.Until(() => _remote.Controller is null);
        _port.Disconnect(Phone);
        _clock.Advance(2);
        await EnterAsync();
        Assert.Equal(3, _announced.Count);
    }

    [Fact]
    public async Task AFailedSaveIsReportedAndTheStopHoldsUntilARestart()
    {
        await EnterAsync();
        Directory.CreateDirectory(Path.Combine(_folder.Path, "devices.json.tmp"));
        _remote.Stop(Phone);
        Assert.Contains(_notices, notice => notice.Id == MessageId.SettingsFailed);
        await HearsAsync(PcMessageType.TakeBack, "");
        await HearsAsync(PcMessageType.ControlState, Off);
        Assert.Null(_remote.Controller);
    }

    private void End(string way)
    {
        switch (way)
        {
            case "stop": _remote.Stop(Phone); break;
            case "reclaim": _remote.Reclaim(); break;
            case "take back": _remote.TakeBack(); break;
            case "lock": _remote.SetLocked(true); break;
            case "permission": _profiles.Update(Phone, saved => saved!.WithControlsThisPc(false)); break;
            case "kind": _profiles.Update(Phone, saved => saved! with { Kind = DeviceKind.Pc }); break;
            case "dispose": _remote.Dispose(); break;
            case "lost": _port.Disconnect(Phone); break;
        }
    }

    private async Task AgainAsync(double seconds)
    {
        Leave();
        await Limits.Until(() => _remote.Controller is null);
        _clock.Advance(seconds);
        Enter();
        await HearsAsync(PcMessageType.EnterReply, Yes);
    }

    private async Task StoppedByFloodAsync()
    {
        await Limits.Until(() => !_notices.IsEmpty);
        Assert.Equal(new StatusMessage(MessageId.PhoneFlooded, "Phone"), _notices.Single());
        Assert.Null(_remote.Controller);
        Assert.True(_folder.Profiles().For(Phone)!.ControlStopped);
    }

    private ManualResetEventSlim Hold()
    {
        var hold = new ManualResetEventSlim();
        _player.BeforeCall = () => hold.Wait(Limits.Wait);
        _held = hold;
        Report([2, .. Hid.Mouse(MouseButtons.None, 0, 0)]);
        return hold;
    }

    private ManualResetEventSlim? _held;

    private async Task ConnectAsync()
    {
        _port.Connect(Phone, 4);
        await HearsAsync(PcMessageType.ControlState, Ready);
    }

    private async Task EnterAsync()
    {
        await ConnectAsync();
        Enter();
        await HearsAsync(PcMessageType.EnterReply, Yes);
        Assert.Equal(Phone, _remote.Controller);
    }

    private void Enter() => _port.Receive(Phone, PcMessageType.Enter, """{"fraction":0}""");
    private void Leave() => _port.Receive(Phone, PcMessageType.Leave, "");
    private void Report(byte[] content) => _port.Receive(Phone, PcMessageType.Report, content);
    private void Write(string text) => _port.Receive(Phone, PcMessageType.Write, text);

    private async Task HearsAsync(PcMessageType type, string content)
    {
        var (_, heard, json) = await _port.NextAsync();
        Assert.Equal((type, content), (heard, json));
    }
}
