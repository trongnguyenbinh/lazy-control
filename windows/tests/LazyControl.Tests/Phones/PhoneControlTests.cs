using System.Collections.Concurrent;
using System.Net;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class PhoneControlTests : IClassFixture<TestKeys>, IAsyncLifetime
{
    private readonly TestFolder _folder = new();
    private readonly TestKeys _keys;
    private readonly PcPort _port = new();
    private readonly PcIdentity _desk;
    private readonly PcIdentity _identity;
    private readonly PcNetwork _network;
    private readonly DeviceProfileStore _profiles;
    private readonly PcEntrance _entrance;
    private readonly SwitchController _controller;
    private readonly ConcurrentQueue<StatusMessage> _notices = [];
    private readonly ConcurrentQueue<(int, int)> _cursor = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _running;
    private SimulatedPhone _phone;
    private string? _copied = "";
    private Func<Task<string?>>? _reading;
    private Action<PcMessage>? _arriving;
    private ManualResetEventSlim? _held;
    private readonly HookedPort _hooked;
    private volatile Task _pause = Task.CompletedTask;
    private readonly ConcurrentQueue<StatusMessage> _ended = [];

    public PhoneControlTests(TestKeys keys)
    {
        _keys = keys;
        _desk = Identity("Desk");
        _identity = Identity("Phone");
        _profiles = _folder.Profiles();
        _network = new(_desk, "Desk", _profiles, new() { Bind = IPAddress.Loopback, Port = 0, Discover = false });
        _port.Received += (_, message) => _arriving?.Invoke(message);
        _hooked = new(_port);
        _entrance = new(_hooked);
        _entrance.TakenBack += _ => _held?.Wait(TimeSpan.FromSeconds(5));
        _controller = new(new DeviceLinks(new NoLink(), _hooked), _profiles, () => new([new("One", 0, 0, 1920, 1080)]),
            (x, y) => _cursor.Enqueue((x, y)), _ => _pause, readClipboard: () => _reading?.Invoke() ?? Task.FromResult<string?>(_copied), pcs: _entrance);
        _controller.Notice += _notices.Enqueue;
        _controller.NoticeEnded += _ended.Enqueue;
        _port.Use(_network);
        _network.Start();
        _phone = new(new PhonePeer(_identity, _network.Port));
        _profiles.Save(new DeviceProfile(_phone.Address, "Tab")
        {
            Approved = true, Kind = DeviceKind.Phone, Monitor = "One", Edge = ScreenEdge.Right, Speed = 2, ReverseScroll = true
        });
        _running = Task.Run(() => _controller.RunAsync(_stop.Token));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _stop.CancelAsync();
        await _running.WaitAsync(Limits.Wait);
        _phone.Dispose();
        _network.Dispose();
        _desk.Dispose();
        _identity.Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Fact]
    public async Task EntersPlaysAndReturnsOverTheEdge()
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _controller.Router.Move(3, -4);
        _controller.Router.Button(MouseButtons.Left, true);
        _controller.Router.Button(MouseButtons.Left, false);
        _controller.Router.Wheel(120, false);
        _controller.Router.Key(0x1E, 0x41, true);
        _controller.Router.Key(0x1E, 0x41, false);
        await LogAsync("enter {\"edge\":0,\"fraction\":0.5}", "move 6 -8 0 0", "press 1", "lift", "move 0 0 -1 0",
            "010000040000000000", "010000000000000000");
        await _phone.PushBackAsync(0.25);
        await Limits.Until(() => _controller.Target is null);
        await Limits.Until(() => _phone.Log[^1] == "leave");
        Assert.Equal(8, _phone.Log.Count);
        Assert.Equal((1916, 269), _cursor.Last());
        Assert.False(_controller.Router.Remote);
        Assert.Empty(_notices);
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("next")]
    [InlineData("secure")]
    [InlineData("app")]
    [InlineData("removed")]
    public async Task AHeldButtonIsCancelledAndNotLifted(string way)
    {
        await ConnectAsync("ready");
        _controller.Enter(_phone.Address);
        await EnteredAsync();
        _controller.Router.Button(MouseButtons.Left, true);
        switch (way)
        {
            case "shortcut": Shortcut(0x10, 0x51); break;
            case "next": Shortcut(0x3A, 0x14); break;
            case "secure": Shortcut(0x53, 0x2E); break;
            case "app": _controller.ReturnLocal(); break;
            case "removed": _profiles.Update(_phone.Address, saved => saved!.Revoked()); break;
        }
        await Limits.Until(() => _controller.Target is null);
        if (way == "removed") await Limits.Until(() => _port.Devices.Count == 0);
        else await Limits.Until(() => _phone.Log.Contains("cancel"));
        Assert.DoesNotContain("lift", _phone.Log);
        Assert.False(_controller.Router.Remote);
    }

    [Theory]
    [InlineData("off", MessageId.PhoneControlOff)]
    [InlineData("locked", MessageId.PhoneLocked)]
    [InlineData("resting", MessageId.PhoneControlOff)]
    [InlineData(null, MessageId.PhoneControlOff)]
    public async Task IsNotEnteredBeforeReadyAndTellsWhy(string? state, MessageId expected)
    {
        await ConnectAsync(state);
        Push();
        await NoticesAsync(expected);
        Push();
        Push();
        _controller.Enter(_phone.Address);
        await NoticesAsync(expected, expected);
        Shortcut(0x3A, 0x14);
        await NoticesAsync(expected, expected, state is null ? MessageId.NoDevice : expected);
        Assert.Equal("Tab", _notices.First().Detail);
        Assert.Null(_controller.Target);
        Assert.False(_controller.Router.Remote);
        Assert.True(_profiles.For(_phone.Address) is { Monitor: "One", Edge: ScreenEdge.Right });
        await _phone.TellAsync("ready");
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { IsReady: true });
        Push();
        await EnteredAsync();
        Assert.Equal(["enter {\"edge\":0,\"fraction\":0.5}"], _phone.Log);
    }

    [Fact]
    public async Task APushTellsAgainAfterTheStateChanged()
    {
        await ConnectAsync("off");
        Push();
        await NoticesAsync(MessageId.PhoneControlOff);
        await _phone.TellAsync("locked");
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { Known: PhoneState.Locked });
        Push();
        await NoticesAsync(MessageId.PhoneControlOff, MessageId.PhoneLocked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenThePhoneEndsControlThePointerComesBackOnce(bool sendsTakeBack)
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        if (sendsTakeBack) await _phone.StopAsync("locked");
        else await _phone.TellAsync("off");
        await Limits.Until(() => _controller.Target is null);
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { IsReady: false });
        await _phone.TellAsync("ready");
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { IsReady: true });
        Assert.Null(_controller.Target);
        _controller.Enter(_phone.Address);
        await EnteredAsync();
        Assert.Equal([MessageId.PhoneTakenBack], _notices.Select(notice => notice.Id));
        Assert.Equal(2, _phone.Log.Count(entry => entry.StartsWith("enter")));
    }

    [Fact]
    public async Task ARefusalNamesAnotherPc()
    {
        await ConnectAsync("ready");
        _phone.HasOtherPc = true;
        Push();
        await NoticesAsync(MessageId.PhoneRefused);
        await Limits.Until(() => _controller.Target is null && _phone.Log[^1] == "leave");
        Assert.Equal(2, _phone.Log.Count);
    }

    [Fact]
    public async Task AStateThatIsNoLongerReadyRefusesWhileWaiting()
    {
        await ConnectAsync("ready");
        _phone.Answers = false;
        Push();
        await Limits.Until(() => _phone.Log.Count == 1);
        await _phone.TellAsync("locked");
        await NoticesAsync(MessageId.PhoneLocked);
        await Limits.Until(() => _controller.Target is null);
    }

    [Theory]
    [InlineData("off")]
    [InlineData("locked")]
    public async Task ATakeBackWhileEnteringIsNotARefusal(string state)
    {
        await ConnectAsync("ready");
        _phone.Answers = false;
        Push();
        await Limits.Until(() => _phone.Log.Count == 1);
        await _phone.StopAsync(state);
        await NoticesAsync(MessageId.PhoneTakenBack);
        await Limits.Until(() => _controller.Target is null && _phone.Log[^1] == "leave");
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { IsReady: false });
        Assert.Equal([MessageId.PhoneTakenBack], _notices.Select(notice => notice.Id));
        Assert.False(_controller.Router.Remote);
    }

    [Theory]
    [InlineData("app", true)]
    [InlineData("app", false)]
    [InlineData("secure", true)]
    [InlineData("secure", false)]
    [InlineData("next", true)]
    [InlineData("next", false)]
    public async Task OnlyAReleaseTheUserMadeIsSentBeforeTheEnd(string way, bool isReleased)
    {
        await ConnectAsync("ready");
        _controller.Enter(_phone.Address);
        await EnteredAsync();
        _controller.Router.Button(MouseButtons.Left, true);
        await Limits.Until(() => _phone.Log.Contains("press 1"));
        var pause = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pause = pause.Task;
        _controller.Router.Move(1, 0);
        await Limits.Until(() => _phone.Log.Contains("move 2 0 0 0"));
        if (isReleased) _controller.Router.Button(MouseButtons.Left, false);
        if (way == "app") _controller.ReturnLocal();
        else if (way == "secure") Shortcut(0x53, 0x2E);
        else Shortcut(0x3A, 0x14);
        pause.SetResult();
        await Limits.Until(() => _phone.Log[^1] is "leave" or "cancel" && _phone.Log.Contains("leave"));
        Assert.Equal(isReleased, _phone.Log.Contains("lift"));
        Assert.Equal(!isReleased, _phone.Log.Contains("cancel"));
    }

    [Fact]
    public async Task AShortcutThatKeepsControlLiftsTheHeldButton()
    {
        await ConnectAsync("ready");
        _controller.Enter(_phone.Address);
        await EnteredAsync();
        _controller.Router.Button(MouseButtons.Left, true);
        Shortcut(0x46, 0x91);
        await Limits.Until(() => _phone.Log.Contains("lift"));
        Assert.Equal(_phone.Address, _controller.Target);
    }

    [Theory]
    [InlineData("off", "ready", MessageId.PhoneControlOff)]
    [InlineData("locked", "ready", MessageId.PhoneLocked)]
    [InlineData("off", "locked", MessageId.PhoneControlOff)]
    [InlineData("off", null, MessageId.PhoneControlOff)]
    [InlineData(null, "ready", MessageId.PhoneControlOff)]
    [InlineData(null, null, MessageId.PhoneControlOff)]
    public async Task AReasonEndsWhenItNoLongerHolds(string? before, string? after, MessageId expected)
    {
        await ConnectAsync(before);
        Push();
        await NoticesAsync(expected);
        Assert.Empty(_ended);
        if (after is null) _phone.Dispose();
        else await _phone.TellAsync(after);
        await Limits.Until(() => _ended.Count == 1);
        Assert.Equal(new StatusMessage(expected, "Tab"), _ended.Single());
    }

    [Fact]
    public async Task AReasonHoldsWhileOnlyTypingChanges()
    {
        await ConnectAsync("off");
        Push();
        await NoticesAsync(MessageId.PhoneControlOff);
        await _phone.TellAsync("off", typing: false);
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { Typing: false });
        Assert.Empty(_ended);
        await _phone.TellAsync("ready");
        await Limits.Until(() => _ended.Count == 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheBlockedNoticeEndsWithTheBlockOrTheControl(bool isUnblocked)
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        await _phone.SendAsync(PcMessageType.Blocked, 1);
        await NoticesAsync(MessageId.PhoneBlocked);
        Assert.Empty(_ended);
        if (isUnblocked) await _phone.SendAsync(PcMessageType.Blocked, 0);
        else _controller.ReturnLocal();
        await Limits.Until(() => _ended.Count == 1);
        Assert.Equal(new StatusMessage(MessageId.PhoneBlocked, "Tab"), _ended.Single());
        Assert.Equal(isUnblocked, _controller.Target is not null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALostLinkBringsThePointerBackAndForgetsTheState(bool isSilent)
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _controller.Router.Button(MouseButtons.Left, true);
        if (isSilent) _phone.IsSilent = true;
        else _phone.Dispose();
        await Limits.Until(() => _controller.Target is null);
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is null);
        Assert.False(_controller.Router.Remote);
        _phone.Dispose();
        _phone = new(new PhonePeer(_identity, _network.Port));
        await ConnectAsync(null);
        _notices.Clear();
        Push();
        await NoticesAsync(MessageId.PhoneControlOff);
        Assert.Empty(_phone.Log);
    }

    [Fact]
    public async Task ShowsWhileThePhoneIsBlocked()
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        Assert.False(_controller.IsBlocked);
        await _phone.SendAsync(PcMessageType.Blocked, 1);
        await Limits.Until(() => _controller.IsBlocked);
        await NoticesAsync(MessageId.PhoneBlocked);
        await _phone.SendAsync(PcMessageType.Blocked, 0);
        await Limits.Until(() => !_controller.IsBlocked);
        await _phone.SendAsync(PcMessageType.Blocked, 1);
        await Limits.Until(() => _controller.IsBlocked);
        _controller.ReturnLocal();
        await Limits.Until(() => !_controller.IsBlocked);
    }

    [Fact]
    public async Task PasteWritesTheCleanTextAfterReleasingTheKeys()
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _copied = "Tiếng\r\nViệt\u001b";
        Shortcut(0x2F, 0x56);
        await Limits.Until(() => _phone.Log.Contains("write Tiếng\nViệt"));
        Assert.Equal("010000000000000000", _phone.Log[^2]);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task PasteKeepsItsPlaceBetweenTheKeys()
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _copied = "secret";
        _controller.Router.Key(0x1E, 0x41, true);
        _controller.Router.Key(0x1E, 0x41, false);
        Shortcut(0x2F, 0x56);
        _controller.Router.Key(0x30, 0x42, true);
        _controller.Router.Key(0x30, 0x42, false);
        await Limits.Until(() => _phone.Log.Contains("010000050000000000") && _phone.Log[^1] == "010000000000000000");
        var log = _phone.Log.ToList();
        var written = log.IndexOf("write secret");
        Assert.InRange(log.IndexOf("010000040000000000"), 1, written - 2);
        Assert.Equal(["010000000000000000", "write secret", "010000050000000000", "010000000000000000"], log[(written - 1)..]);
        Assert.Empty(_notices);
    }

    [Theory]
    [InlineData("a", 5000, "", 5000)]
    [InlineData("a", 5001, "", 5000)]
    [InlineData("ế", 200_000, "", 5000)]
    [InlineData("a", 4999, "👋", 4999)]
    [InlineData("a", 4998, "👋", 5000)]
    [InlineData("a", 4998, "👋b", 5000)]
    [InlineData("a", 4999, "ế", 5000)]
    [InlineData("a", 4999, "\r\n", 5000)]
    public async Task PasteCutsAtTheLimitOfAMessageAndSaysSo(string start, int count, string end, int written)
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _copied = string.Concat(Enumerable.Repeat(start, count)) + end;
        Shortcut(0x2F, 0x56);
        await Limits.Until(() => _phone.Log.Any(entry => entry.StartsWith("write ")));
        _controller.Router.Key(0x01, 0x1B, true);
        await Limits.Until(() => _phone.Log[^1] == "010000290000000000");
        var clean = _copied.Replace("\r\n", "\n");
        Assert.Equal("write " + clean[..written], Assert.Single(_phone.Log, entry => entry.StartsWith("write ")));
        Assert.Equal(clean.Length > written ? [new StatusMessage(MessageId.PasteCut, "5000")] : [], _notices);
        Assert.Single(_port.Devices);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\u0000\u0007")]
    public async Task PasteWithoutTextWritesNothingAndSaysSo(string? copied)
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _copied = copied;
        Shortcut(0x2F, 0x56);
        await NoticesAsync(MessageId.PasteEmpty);
        await AssertNothingIsWrittenAsync();
    }

    [Fact]
    public async Task AClipboardThatCannotBeReadIsToldWithoutItsText()
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _reading = () => Task.FromException<string?>(new InvalidOperationException("secret"));
        Shortcut(0x2F, 0x56);
        await NoticesAsync(MessageId.PasteFailed);
        Assert.Equal("", _notices.Single().Detail);
        await AssertNothingIsWrittenAsync();
    }

    [Theory]
    [InlineData("user")]
    [InlineData("phone")]
    [InlineData("link")]
    public async Task PasteThatMeetsTheEndOfControlWritesNothing(string end)
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        var read = await StartReadingAsync();
        if (end == "user") _controller.ReturnLocal();
        else if (end == "phone") await _phone.StopAsync("off");
        else _phone.Dispose();
        await Limits.Until(() => !_controller.Router.Remote);
        read.SetResult("secret");
        await Limits.Until(() => _controller.Target is null);
        if (end != "link") await Limits.Until(() => _phone.Log[^1] == "leave");
        Assert.DoesNotContain(_phone.Log, entry => entry.Contains("write", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(end == "phone" ? [MessageId.PhoneTakenBack] : [], _notices.Select(notice => notice.Id));
        Assert.DoesNotContain(_notices, notice => notice.Detail.Contains("secret"));
    }

    [Fact]
    public async Task TypingThatTurnsOffDuringThePasteIsToldAndControlGoesOn()
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        var read = await StartReadingAsync();
        await _phone.TellAsync("ready", typing: false);
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { Typing: false });
        read.SetResult("secret");
        await NoticesAsync(MessageId.PhoneMouseOnly);
        await AssertNothingIsWrittenAsync();
    }

    [Fact]
    public async Task TypingThatTurnsOffJustBeforeTheWriteDoesNotEndControl()
    {
        using var isArriving = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _arriving = message =>
        {
            if (message.Type != PcMessageType.ControlState) return;
            isArriving.Set();
            release.Wait(TimeSpan.FromSeconds(5));
        };
        await _phone.TellAsync("ready", typing: false);
        Assert.True(await Task.Run(() => isArriving.Wait(TimeSpan.FromSeconds(5))));
        Assert.True(_entrance.StateOf(_phone.Address) is { CanType: true });
        _copied = "secret";
        Shortcut(0x2F, 0x56);
        try
        {
            await NoticesAsync(MessageId.PhoneMouseOnly);
        }
        finally
        {
            release.Set();
        }
        await AssertNothingIsWrittenAsync();
    }

    [Theory]
    [InlineData("off", true)]
    [InlineData("locked", true)]
    [InlineData("ready", false)]
    public async Task ATakeBackJustBeforeTheWriteIsTheOnlyNotice(string state, bool typing)
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _copied = "secret";
        _hooked.Before = async type =>
        {
            if (type != PcMessageType.Write) return;
            if (state == "ready")
            {
                await _phone.TellAsync(state, typing);
                await Limits.Until(() => _entrance.StateOf(_phone.Address) is { Typing: false });
                await _phone.SendAsync(PcMessageType.TakeBack);
            }
            else
            {
                await _phone.StopAsync(state);
                await Limits.Until(() => _entrance.StateOf(_phone.Address) is { IsReady: false });
            }
            await Limits.Until(() => !_controller.Router.Remote);
        };
        Shortcut(0x2F, 0x56);
        await Limits.Until(() => _controller.Target is null && _phone.Log[^1] == "leave");
        Assert.Equal([MessageId.PhoneTakenBack], _notices.Select(notice => notice.Id));
        Assert.DoesNotContain(_phone.Log, entry => entry.Contains("write", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ALongTextThatIsNotWrittenIsNotCalledCut()
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _copied = new string('a', 5001);
        _hooked.Before = async type =>
        {
            if (type != PcMessageType.Write) return;
            await _phone.TellAsync("ready", typing: false);
            await Limits.Until(() => _entrance.StateOf(_phone.Address) is { Typing: false });
        };
        Shortcut(0x2F, 0x56);
        await NoticesAsync(MessageId.PhoneMouseOnly);
        await AssertNothingIsWrittenAsync();
        Assert.Equal([MessageId.PhoneMouseOnly], _notices.Select(notice => notice.Id));
    }

    [Fact]
    public async Task ControlThatEndsAfterTheReleaseWritesNothing()
    {
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        var read = await StartReadingAsync();
        _hooked.Before = type =>
        {
            if (type == PcMessageType.Report) _controller.ReturnLocal();
            return Task.CompletedTask;
        };
        read.SetResult("secret");
        await Limits.Until(() => _controller.Target is null && _phone.Log[^1] == "leave");
        Assert.Equal("010000000000000000", _phone.Log[^2]);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task APasteOfAPhoneThatHasJustStoppedGivesOnlyThatReason()
    {
        using var release = new ManualResetEventSlim();
        await ConnectAsync("ready");
        Push();
        await EnteredAsync();
        _held = release;
        await _phone.TellAsync("off");
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { IsReady: false });
        Shortcut(0x2F, 0x56);
        _controller.Router.Key(0x01, 0x1B, true);
        try
        {
            await Limits.Until(() => _phone.Log.Count(entry => entry.StartsWith("forbidden")) > 0 || _phone.Log[^1] == "010000290000000000");
        }
        finally
        {
            release.Set();
        }
        await Limits.Until(() => _controller.Target is null);
        Assert.Equal([MessageId.PhoneTakenBack], _notices.Select(notice => notice.Id));
    }

    [Fact]
    public async Task WithoutTypingNothingIsWrittenButKeysAreSent()
    {
        await ConnectAsync("ready", typing: false);
        Push();
        await EnteredAsync();
        _copied = "secret";
        Shortcut(0x2F, 0x56);
        await NoticesAsync(MessageId.PhoneMouseOnly);
        Assert.NotEqual(WriteResult.Sent, await _entrance.WriteAsync(_phone.Address, "secret"));
        await Assert.ThrowsAnyAsync<IOException>(() => _port.SendAsync(_phone.Address, PcMessageType.Write, "secret"u8.ToArray()));
        _controller.Router.Key(0x01, 0x1B, true);
        await Limits.Until(() => _phone.Log[^1] == "010000290000000000");
        Assert.DoesNotContain(_phone.Log, entry => entry.StartsWith("write"));
    }

    [Fact]
    public async Task WriteOutsideControlIsNotSent()
    {
        await ConnectAsync("ready");
        Assert.NotEqual(WriteResult.Sent, await _entrance.WriteAsync(_phone.Address, "secret"));
        await Assert.ThrowsAnyAsync<IOException>(() => _port.SendAsync(_phone.Address, PcMessageType.Write, "secret"u8.ToArray()));
        Assert.Empty(_phone.Log);
    }

    [Fact]
    public async Task AValidWriteOfAPhoneIsIgnoredAndAnInvalidOneClosesTheSession()
    {
        await ConnectAsync("off");
        await _phone.SendAsync(PcMessageType.Write, "hello"u8.ToArray());
        await _phone.TellAsync("ready");
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { IsReady: true });
        await _phone.SendAsync(PcMessageType.Write, 0x1b);
        await Limits.Until(() => _port.Devices.Count == 0);
    }

    [Fact]
    public async Task TheStateOfAPcIsIgnored()
    {
        _phone.Dispose();
        _phone = new(new PhonePeer(_identity, _network.Port, "pc"));
        await _phone.ConnectAsync();
        await Limits.Until(() => _port.Devices.Count == 1);
        await _phone.TellAsync("off");
        _phone.HasOtherPc = true;
        _controller.Enter(_phone.Address);
        await NoticesAsync(MessageId.PcRefused);
        Assert.Null(_entrance.StateOf(_phone.Address));
    }

    private async Task ConnectAsync(string? state, bool typing = true)
    {
        await _phone.ConnectAsync();
        await Limits.Until(() => _port.Devices.Count == 1);
        if (state is null) return;
        await _phone.TellAsync(state, typing);
        await Limits.Until(() => _entrance.StateOf(_phone.Address) is { } known && known.State == state);
    }

    private async Task<TaskCompletionSource<string?>> StartReadingAsync()
    {
        var read = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var isReading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _reading = () =>
        {
            isReading.SetResult();
            return read.Task;
        };
        Shortcut(0x2F, 0x56);
        await isReading.Task.WaitAsync(Limits.Wait);
        return read;
    }

    private async Task AssertNothingIsWrittenAsync()
    {
        _controller.Router.Key(0x01, 0x1B, true);
        await Limits.Until(() => _phone.Log[^1] == "010000290000000000");
        Assert.DoesNotContain(_phone.Log, entry => entry.Contains("write", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(_phone.Address, _controller.Target);
        Assert.DoesNotContain(_notices, notice => notice.Detail.Contains("secret"));
    }

    private void Push() => _controller.LocalMoved(1940, 540);

    private Task EnteredAsync() => Limits.Until(() => _controller.Target == _phone.Address
        && _phone.Log.LastOrDefault(entry => entry.StartsWith("enter") || entry == "leave")?.StartsWith("enter") == true);

    private async Task LogAsync(params string[] expected)
    {
        await Limits.Until(() => _phone.Log.Count >= expected.Length);
        Assert.Equal(expected, _phone.Log);
    }

    private async Task NoticesAsync(params MessageId[] expected)
    {
        await Limits.Until(() => _notices.Count >= expected.Length);
        Assert.Equal(expected, _notices.Select(notice => notice.Id));
    }

    private void Shortcut(int scan, int virtualKey)
    {
        _controller.Router.Key(0x1D, 0x11, true);
        _controller.Router.Key(0x38, 0x12, true);
        _controller.Router.Key(scan, virtualKey, true);
        _controller.Router.Key(scan, virtualKey, false);
        _controller.Router.Key(0x38, 0x12, false);
        _controller.Router.Key(0x1D, 0x11, false);
    }

    private PcIdentity Identity(string name) => _keys.Open(Path.Combine(_folder.Path, $"{name}.cer"));

    private sealed class HookedPort(IPcPort port) : IPcPort
    {
        public Func<PcMessageType, Task>? Before { get; set; }
        public IReadOnlyList<RemoteDevice> Devices => port.Devices;
        public OpenFileLink? OpenFiles { get => port.OpenFiles; set => port.OpenFiles = value; }
        public event Action? DevicesChanged { add => port.DevicesChanged += value; remove => port.DevicesChanged -= value; }
        public event Action<string, int>? Connected { add => port.Connected += value; remove => port.Connected -= value; }
        public event Action<string, PcMessage>? Received { add => port.Received += value; remove => port.Received -= value; }

        public async Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default)
        {
            if (Before is { } before) await before(type);
            await port.SendAsync(address, type, content);
        }

        public void SetControl(string address, bool active) => port.SetControl(address, active);

        public void SetFiles(string address, bool on) => port.SetFiles(address, on);
    }

    private sealed class NoLink : IHidLink
    {
        public IReadOnlyList<RemoteDevice> Devices => [];
        public event Action? DevicesChanged { add { } remove { } }
        public Task SendAsync(string address, byte reportId, byte[] report) => Task.CompletedTask;
    }
}
