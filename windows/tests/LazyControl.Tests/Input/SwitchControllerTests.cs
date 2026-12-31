using System.Collections.Concurrent;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class SwitchControllerTests : IDisposable
{
    private const string Pad = "000000000001", Phone = "000000000002";
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}.json");
    private readonly CancellationTokenSource _stop = new();
    private readonly FakeLink _link = new();
    private readonly ConcurrentQueue<(int X, int Y)> _cursor = new();
    private readonly ConcurrentQueue<MessageId> _notices = new();
    private readonly ConcurrentQueue<string> _details = new();
    private readonly DeviceProfileStore _profiles;
    private readonly SwitchController _controller;
    private readonly Task _run;
    private volatile Func<Task<string?>> _clipboard = () => Task.FromResult<string?>(null);

    public SwitchControllerTests()
    {
        _profiles = new DeviceProfileStore(_path);
        _profiles.Save(new DeviceProfile(Pad, "iPad")
        {
            Approved = true, Monitor = "A", Edge = ScreenEdge.Right, Width = 1000, Height = 800
        });
        _profiles.Save(new DeviceProfile(Phone, "Phone"));
        _controller = new SwitchController(_link, _profiles,
            () => new ScreenLayout([new("A", 0, 0, 1920, 1080)]), (x, y) => _cursor.Enqueue((x, y)), _ => Task.CompletedTask,
            readClipboard: () => _clipboard());
        _controller.Notice += notice =>
        {
            _details.Enqueue(notice.Detail);
            _notices.Enqueue(notice.Id);
        };
        _run = Task.Run(() => _controller.RunAsync(_stop.Token));
    }

    public void Dispose()
    {
        _stop.Cancel();
        _run.Wait(5000);
        File.Delete(_path);
    }

    [Fact]
    public async Task Next_visits_only_approved_devices()
    {
        PressNext();
        await Until(() => _controller.Target == Pad);
        PressNext();
        await Until(() => _controller.Target is null);

        Assert.DoesNotContain(_link.Sent, sent => sent.Address == Phone);
    }

    [Fact]
    public async Task Pushing_the_edge_enters_and_pins_the_pointer()
    {
        _controller.LocalMoved(1930, 540);
        _controller.LocalMoved(1930, 540);

        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        Assert.Equal(Hid.Mouse(MouseButtons.None, -32767, -32767), MouseReports()[0]);
    }

    [Fact]
    public async Task Locked_pointer_does_not_cross()
    {
        _controller.SetLocked(true);
        for (var i = 0; i < 5; i++) _controller.LocalMoved(1930, 540);
        PressNext();

        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
    }

    [Fact]
    public async Task Leaving_releases_everything_on_the_device_first()
    {
        PressNext();
        await Until(() => _controller.Target == Pad);
        _controller.Router.Key(0x1E, 0x41, true);
        _controller.ReturnLocal();
        await Until(() => _controller.Target is null);

        var last = _link.Sent.TakeLast(3).Select(sent => sent.Report).ToList();
        Assert.Equal(Hid.Keyboard(Modifiers.None), last[0]);
        Assert.Equal(Hid.Mouse(MouseButtons.None, 0, 0), last[1]);
        Assert.Equal(Hid.Consumer(0), last[2]);
        Assert.False(_controller.Router.Remote);
    }

    [Fact]
    public async Task Losing_the_device_returns_input_at_once()
    {
        PressNext();
        await Until(() => _controller.Target == Pad);

        _link.Disconnect(Pad);

        Assert.False(_controller.Router.Remote);
        await Until(() => _controller.Target is null);
    }

    [Fact]
    public async Task Lost_device_gets_no_release_and_no_notice()
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);

        _link.Disconnect(Pad);
        await Until(() => _controller.Target is null);
        await Settled();

        Assert.Equal(2, _link.Sent.Count);
        Assert.Equal([MessageId.PointerLocked], _notices);
    }

    [Fact]
    public async Task Losing_the_device_while_entering_returns_input()
    {
        var changes = 0;
        _controller.Changed += () => Interlocked.Increment(ref changes);
        _link.DuringDevicesRead = () => _link.Disconnect(Pad);
        _controller.LocalMoved(1930, 540);
        _controller.LocalMoved(1930, 540);

        await Until(() => _controller.Target is null && Volatile.Read(ref changes) > 0);
        await Settled();
        Assert.False(_controller.Router.Remote);
        Assert.Null(_controller.Target);
        Assert.Empty(_link.Sent);
        Assert.Equal([MessageId.PointerLocked], _notices);
    }

    [Fact]
    public async Task Stopping_releases_the_device_and_returns_input()
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        _controller.Router.Key(0x1E, 0x41, true);
        await Until(() => KeyboardReports(Pad).Count == 1);

        _stop.Cancel();
        await _run;

        Assert.False(_controller.Router.Remote);
        Assert.Null(_controller.Target);
        Assert.Equal([Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.TakeLast(3).Select(sent => sent.Report));
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("tray")]
    [InlineData("error")]
    public async Task Next_queued_before_a_return_does_not_take_input_back(string way)
    {
        var fail = await StallOnKey();
        PressNext();
        var captured = WatchCapture();
        Return(way);
        fail();

        await Until(() => _controller.Target is null);
        await Settled();
        Assert.False(captured());
        Assert.Null(_controller.Target);
        Assert.False(_controller.Router.Remote);
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("tray")]
    public async Task Rotate_queued_before_a_return_does_nothing(string way)
    {
        var fail = await StallOnKey();
        PressWithCtrlAlt(0x13, 0x52);
        var captured = WatchCapture();
        Return(way);
        fail();

        await Until(() => _controller.Target is null);
        await Settled();
        Assert.False(captured());
        Assert.Equal(1000, _profiles.For(Pad)!.Width);
    }

    [Fact]
    public async Task Enter_queued_before_a_return_does_not_take_input_back()
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        var hold = Stall();
        _controller.ReturnLocal();
        await Until(() => _link.Waiting);
        _controller.LocalMoved(1930, 540);
        _controller.LocalMoved(1930, 540);
        var captured = WatchCapture();
        _controller.ReturnLocal();
        hold.SetResult();

        await Until(() => _controller.Target is null);
        await Settled();
        Assert.False(captured());
        Assert.Null(_controller.Target);
        Assert.False(_controller.Router.Remote);
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("tray")]
    public async Task Next_pressed_after_a_return_still_works(string way)
    {
        var fail = await StallOnKey();
        PressNext();
        Return(way);
        PressNext();
        fail();

        await Until(() => _controller.Target == Pad && MouseReports().Count == 5);
        Assert.True(_controller.Router.Remote);
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("tray")]
    public async Task Return_during_a_switch_does_not_reach_the_next_device(string way)
    {
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true });
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        _link.HoldOnly = Hid.MouseId;
        var hold = Stall();
        PressNext();
        await Until(() => _link.Waiting);
        var captured = WatchCapture();
        Return(way);
        hold.SetResult();

        await Until(() => _controller.Target is null);
        await Settled();
        Assert.False(captured());
        Assert.False(_controller.Router.Remote);
        Assert.DoesNotContain(_link.Sent, sent => sent.Address == Phone);
        Assert.Single(_cursor);
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("tray")]
    public async Task Return_during_an_entry_stops_it(string way)
    {
        var hold = Stall();
        PressNext();
        await Until(() => _link.Waiting);
        Return(way);
        Assert.False(_controller.Router.Remote);
        hold.SetResult();

        await Until(() => _controller.Target is null);
        await Settled();
        Assert.False(_controller.Router.Remote);
        Assert.Equal([Hid.Mouse(MouseButtons.None, -32767, -32767), Hid.Mouse(MouseButtons.None, 0, 0)], MouseReports());
    }

    [Fact]
    public async Task Pushing_back_with_a_button_held_does_not_return()
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        _controller.Router.Button(MouseButtons.Left, true);
        await PushBackForOneSecond();
        Assert.Equal(Pad, _controller.Target);
        Assert.True(_controller.Router.Remote);

        _controller.Router.Button(MouseButtons.Left, false);
        _controller.Router.Move(-100, 0);
        await Until(() => _controller.Target is null);
    }

    [Fact]
    public async Task Taking_back_permission_returns_input()
    {
        PressNext();
        await Until(() => _controller.Target == Pad);

        _profiles.Save(_profiles.For(Pad)!.Revoked());

        Assert.False(_controller.Router.Remote);
        await Until(() => _controller.Target is null);
    }

    [Fact]
    public async Task Taking_back_permission_while_entering_returns_input()
    {
        var caller = Environment.CurrentManagedThreadId;
        void RevokeInTheController()
        {
            if (Environment.CurrentManagedThreadId == caller) _link.DuringDevicesRead = RevokeInTheController;
            else _profiles.Save(_profiles.For(Pad)!.Revoked());
        }

        _link.DuringDevicesRead = RevokeInTheController;
        _controller.LocalMoved(1930, 540);
        _controller.LocalMoved(1930, 540);

        await Until(() => _controller.Target is null && _link.Sent.Count == 3);
        Assert.False(_controller.Router.Remote);
        Assert.Equal([Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.Select(sent => sent.Report));
    }

    [Theory]
    [InlineData(EventKind.Keyboard)]
    [InlineData(EventKind.Consumer)]
    [InlineData(EventKind.Mouse)]
    public async Task Input_queued_before_permission_is_taken_back_is_not_sent(EventKind queued)
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _link.Hold = hold.Task;
        _controller.Router.Key(0x1E, 0x41, true);
        await Until(() => _link.Waiting);
        if (queued == EventKind.Keyboard) _controller.Router.Key(0x30, 0x42, true);
        if (queued == EventKind.Consumer) _controller.Router.Key(0x130, 0xAF, true);
        if (queued == EventKind.Mouse) _controller.Router.Move(5, 5);

        _profiles.Save(_profiles.For(Pad)!.Revoked());
        hold.SetResult();

        await Until(() => _controller.Target is null);
        Assert.Equal(
            [Hid.Keyboard(Modifiers.None, 0x04), Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.Skip(2).Select(sent => sent.Report));
    }

    [Fact]
    public async Task Send_that_never_finishes_returns_input()
    {
        var link = new FakeLink { Hold = new TaskCompletionSource().Task };
        var controller = new SwitchController(link, _profiles, () => new ScreenLayout([new("A", 0, 0, 1920, 1080)]),
            (_, _) => { }, _ => Task.CompletedTask, TimeSpan.FromMilliseconds(50));
        var notices = new ConcurrentQueue<(MessageId Id, bool Remote)>();
        controller.Notice += notice => notices.Enqueue((notice.Id, controller.Router.Remote));
        var run = Task.Run(() => controller.RunAsync(_stop.Token));
        controller.LocalMoved(1930, 540);
        controller.LocalMoved(1930, 540);

        await Until(() => notices.Any(notice => notice.Id == MessageId.ReturnedAfterError));
        Assert.Equal([(MessageId.ReleaseFailed, false), (MessageId.ReturnedAfterError, false)], notices);
        Assert.Null(controller.Target);
        _stop.Cancel();
        await run;
    }

    [Fact]
    public async Task Rotate_swaps_the_size_and_enters_again()
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);

        PressWithCtrlAlt(0x13, 0x52);

        await Until(() => MouseReports().Count == 5);
        Assert.Equal((800, 1000), (_profiles.For(Pad)!.Width, _profiles.For(Pad)!.Height));
        Assert.Equal(
            [Hid.Mouse(MouseButtons.None, -32767, -32767), Hid.Mouse(MouseButtons.None, 20, 400),
                Hid.Mouse(MouseButtons.None, 0, 0),
                Hid.Mouse(MouseButtons.None, -32767, -32767), Hid.Mouse(MouseButtons.None, 16, 500)], MouseReports());
        Assert.Equal(Pad, _controller.Target);
        Assert.True(_controller.Router.Remote);
    }

    [Fact]
    public async Task Lock_shortcut_stops_crossing_until_pressed_again()
    {
        PressWithCtrlAlt(0x46, 0x91);
        await Until(() => _notices.Count == 1);
        Assert.True(_controller.Locked);
        _controller.LocalMoved(1930, 540);
        _controller.LocalMoved(1930, 540);

        PressWithCtrlAlt(0x46, 0x91);
        await Until(() => _notices.Count == 2);
        Assert.False(_controller.Locked);
        Assert.Null(_controller.Target);
        Assert.Equal([MessageId.PointerLocked, MessageId.PointerUnlocked], _notices);

        _controller.LocalMoved(1930, 540);
        _controller.LocalMoved(1930, 540);
        await Until(() => _controller.Target == Pad);
    }

    [Fact]
    public async Task Pushing_back_returns_to_the_edge_unless_locked()
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        _controller.SetLocked(true);
        await PushBackForOneSecond();
        Assert.Equal(Pad, _controller.Target);

        _controller.SetLocked(false);
        _controller.Router.Move(-100, 0);

        await Until(() => _cursor.Count == 2);
        Assert.Equal([(960, 540), (1916, 539)], _cursor);
        Assert.Null(_controller.Target);
        Assert.False(_controller.Router.Remote);
        Assert.Equal([Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.TakeLast(3).Select(sent => sent.Report));
    }

    [Fact]
    public async Task Reverse_scroll_turns_both_wheels_around()
    {
        _profiles.Save(_profiles.For(Pad)! with { ReverseScroll = true });
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);

        _controller.Router.Wheel(120, false);
        await Until(() => MouseReports().Count == 3);
        _controller.Router.Wheel(120, true);
        await Until(() => MouseReports().Count == 4);

        Assert.Equal([Hid.Mouse(MouseButtons.None, 0, 0, -1), Hid.Mouse(MouseButtons.None, 0, 0, 0, -1)],
            MouseReports().Skip(2));
    }

    [Fact]
    public async Task Ctrl_is_sent_as_cmd_when_swapped()
    {
        _profiles.Save(_profiles.For(Pad)! with { SwapCtrlCmd = true });
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);

        _controller.Router.Key(0x1D, 0xA2, true);

        await Until(() => KeyboardReports(Pad).Count == 1);
        Assert.Equal(Hid.Keyboard(Modifiers.LeftGui), KeyboardReports(Pad)[0]);
    }

    [Fact]
    public async Task Failed_send_releases_the_device_and_returns_input()
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        _link.FailNext = true;
        _controller.Router.Key(0x1E, 0x41, true);

        await Until(() => _controller.Target is null);
        Assert.False(_controller.Router.Remote);
        Assert.Equal([Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.TakeLast(3).Select(sent => sent.Report));
    }

    [Fact]
    public async Task Key_pressed_during_a_switch_is_released_on_the_new_device()
    {
        var hold = await StartSlowSwitch();
        _controller.Router.Key(0x1E, 0x41, true);
        hold.SetResult();
        await Until(() => _controller.Target == Phone);
        _controller.Router.Key(0x1E, 0x41, false);

        await Until(() => KeyboardReports(Phone).Count == 2);
        Assert.Equal([Hid.Keyboard(Modifiers.None, 0x04), Hid.Keyboard(Modifiers.None)], KeyboardReports(Phone));
    }

    [Fact]
    public async Task Calibration_moves_only_an_approved_connected_device_while_input_is_local()
    {
        await _controller.MoveForCalibrationAsync(Pad, 4, 0);
        Assert.Equal((Pad, Hid.MouseId), _link.Sent.Select(sent => (sent.Address, sent.ReportId)).Single());
        Assert.Equal(Hid.Mouse(MouseButtons.None, 4, 0), MouseReports().Single());

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.MoveForCalibrationAsync(Phone, 4, 0));

        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 3);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.MoveForCalibrationAsync(Pad, 4, 0));
        Assert.Equal(3, MouseReports().Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Calibration_stops_when_permission_or_connection_is_lost(bool revoke)
    {
        await _controller.MoveForCalibrationAsync(Pad, 4, 0);
        if (revoke) _profiles.Update(Pad, profile => profile!.Revoked());
        else _link.Disconnect(Pad);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.MoveForCalibrationAsync(Pad, 4, 0));
        Assert.Single(_link.Sent);
    }

    [Fact]
    public async Task Calibration_send_that_never_finishes_times_out()
    {
        _link.Hold = new TaskCompletionSource().Task;
        var controller = new SwitchController(_link, _profiles, () => new ScreenLayout([]), (_, _) => { },
            sendTimeout: TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAsync<TimeoutException>(() =>
            controller.MoveForCalibrationAsync(Pad, 4, 0).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Calibration_blocks_crossing_without_touching_the_users_lock()
    {
        _controller.Calibrating = true;
        for (var i = 0; i < 5; i++) _controller.LocalMoved(1930, 540);
        PressWithCtrlAlt(0x46, 0x91);
        await Until(() => _notices.Contains(MessageId.PointerLocked));
        Assert.Null(_controller.Target);

        _controller.Calibrating = false;
        Assert.True(_controller.Locked);

        PressWithCtrlAlt(0x46, 0x91);
        await Until(() => _notices.Contains(MessageId.PointerUnlocked));
        for (var i = 0; i < 2; i++) _controller.LocalMoved(1930, 540);
        await Until(() => _controller.Target == Pad);
    }

    [Fact]
    public async Task Emergency_shortcut_during_a_switch_is_not_undone()
    {
        var hold = await StartSlowSwitch();
        _controller.Router.Key(0x1D, 0xA2, true);
        _controller.Router.Key(0x38, 0xA4, true);
        _controller.Router.Key(0x10, 0x51, true);
        var captured = false;
        _controller.Changed += () => captured |= _controller.Router.Remote;
        hold.SetResult();

        await Until(() => _controller.Target is null);
        Assert.False(captured);
    }

    [Fact]
    public async Task Paste_types_the_clipboard_and_keeps_control()
    {
        await Paste("Aá");

        await Until(() => KeyboardReports(Pad).Count == 9);
        Assert.Equal(
            [Hid.Keyboard(Modifiers.LeftShift, 0x04), Hid.Keyboard(Modifiers.None),
                Hid.Keyboard(Modifiers.None, 0x04), Hid.Keyboard(Modifiers.None),
                Hid.Keyboard(Modifiers.None, 0x16), Hid.Keyboard(Modifiers.None)], KeyboardReports(Pad).Skip(3));
        Assert.Equal(Pad, _controller.Target);
        Assert.True(_controller.Router.Remote);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task Paste_on_the_pc_does_not_read_the_clipboard()
    {
        var read = false;
        _clipboard = () =>
        {
            read = true;
            return Task.FromResult<string?>("a");
        };
        PressWithCtrlAlt(0x2F, 0x56);
        PressNext();

        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        Assert.False(read);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Empty_clipboard_is_reported(string? text)
    {
        await Paste(text);

        await Until(() => _notices.Count == 1);
        Assert.Equal([MessageId.PasteEmpty], _notices);
        Assert.Equal(3, KeyboardReports(Pad).Count);
        Assert.Equal(Pad, _controller.Target);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_clipboard_is_reported_without_its_error(bool canceled)
    {
        await Paste(() => throw (canceled ? new OperationCanceledException("private") : new InvalidOperationException("private")));

        await Until(() => _notices.Count == 1);
        Assert.Equal([MessageId.PasteFailed], _notices);
        Assert.Equal([""], _details);
        Assert.Equal(3, KeyboardReports(Pad).Count);
        Assert.Equal(Pad, _controller.Target);
        Assert.True(_controller.Router.Remote);
    }

    [Fact]
    public async Task Clipboard_that_never_answers_is_reported()
    {
        var link = new FakeLink();
        var controller = new SwitchController(link, _profiles, () => new ScreenLayout([new("A", 0, 0, 1920, 1080)]),
            (_, _) => { }, _ => Task.CompletedTask, TimeSpan.FromMilliseconds(200),
            () => new TaskCompletionSource<string?>().Task);
        var notices = new ConcurrentQueue<MessageId>();
        controller.Notice += notice => notices.Enqueue(notice.Id);
        var run = Task.Run(() => controller.RunAsync(_stop.Token));
        controller.LocalMoved(1930, 540);
        controller.LocalMoved(1930, 540);
        await Until(() => link.Sent.Count == 2);

        PressWithCtrlAlt(0x2F, 0x56, controller.Router);

        await Until(() => notices.Count == 1);
        Assert.Equal([MessageId.PasteFailed], notices);
        Assert.Equal(Pad, controller.Target);
        _stop.Cancel();
        await run;
    }

    [Fact]
    public async Task Skipped_characters_are_counted()
    {
        await Paste("a한b😀");

        await Until(() => _notices.Count == 1);
        Assert.Equal([MessageId.PasteSkipped], _notices);
        Assert.Equal(["2"], _details);
        Assert.Equal(7, KeyboardReports(Pad).Count);
    }

    [Theory]
    [InlineData(5000, false)]
    [InlineData(5001, true)]
    public async Task Long_text_is_cut_and_reported(int length, bool cut)
    {
        await Paste(new string('a', length));

        await Until(() => KeyboardReports(Pad).Count == 10003);
        Assert.Equal(cut ? [MessageId.PasteCut] : [], _notices);
        Assert.Equal(cut ? ["5000"] : [], _details);
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("return")]
    [InlineData("revoke")]
    [InlineData("disconnect")]
    public async Task Paste_stops_at_once_and_releases_everything(string reason)
    {
        var hold = await StartSlowPaste("aé한bcd");

        if (reason == "shortcut") PressWithCtrlAlt(0x10, 0x51);
        if (reason == "return") _controller.ReturnLocal();
        if (reason == "revoke") _profiles.Save(_profiles.For(Pad)!.Revoked());
        if (reason == "disconnect") _link.Disconnect(Pad);

        Assert.False(_controller.Router.Remote);
        Assert.True(_link.Waiting);
        hold.SetResult();
        await Until(() => _controller.Target is null);
        Assert.Equal([Hid.Keyboard(Modifiers.None, 0x04)], KeyboardReports(Pad).Skip(3).Where(report => report[2] != 0));
        if (reason == "disconnect") Assert.Equal(Hid.Keyboard(Modifiers.None, 0x04), _link.Sent.Last().Report);
        else Assert.Equal([Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.TakeLast(3).Select(sent => sent.Report));
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task Leaving_while_the_clipboard_is_read_types_and_reports_nothing()
    {
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Paste(() =>
        {
            asked.SetResult();
            return answer.Task;
        });
        await asked.Task;

        PressWithCtrlAlt(0x10, 0x51);
        Assert.False(_controller.Router.Remote);
        answer.SetResult(new string('a', 5001));

        await Until(() => _controller.Target is null);
        Assert.Equal([Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.TakeLast(3).Select(sent => sent.Report));
        Assert.DoesNotContain(KeyboardReports(Pad), report => report[2] != 0);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task Failed_send_during_a_paste_does_not_reveal_the_text()
    {
        await Paste(() =>
        {
            _link.FailNext = true;
            return Task.FromResult<string?>("private");
        });

        await Until(() => _notices.Count == 1 && _controller.Target is null);
        Assert.Equal([MessageId.ReturnedAfterError], _notices);
        Assert.Equal(["gone"], _details);
        Assert.False(_controller.Router.Remote);
        Assert.Equal([Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.Skip(5).Select(sent => sent.Report));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Switching_device_stops_a_paste(bool toPhone)
    {
        if (toPhone) _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true });
        var hold = await StartSlowPaste("a한" + new string('b', 100));

        PressNext();
        hold.SetResult();

        await Until(() => _controller.Target == (toPhone ? Phone : null));
        await Settled();
        Assert.Equal([Hid.Keyboard(Modifiers.None, 0x04)], KeyboardReports(Pad).Skip(3).Where(report => report[2] != 0));
        Assert.Equal([Hid.Keyboard(Modifiers.None), Hid.Mouse(MouseButtons.None, 0, 0), Hid.Consumer(0)],
            _link.Sent.Where(sent => sent.Address == Pad).TakeLast(3).Select(sent => sent.Report));
        Assert.DoesNotContain(KeyboardReports(Phone), report => report[2] != 0);
        Assert.Equal(toPhone, _controller.Router.Remote);
        Assert.Equal([MessageId.PointerLocked], _notices);
    }

    [Fact]
    public async Task Switching_device_while_the_clipboard_is_read_types_and_reports_nothing()
    {
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true });
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Paste(() =>
        {
            asked.SetResult();
            return answer.Task;
        });
        await asked.Task;

        PressNext();
        answer.SetResult(new string('a', 5001));

        await Until(() => _controller.Target == Phone);
        await Settled();
        Assert.DoesNotContain(_link.Sent, sent => sent.ReportId == Hid.KeyboardId && sent.Report[2] != 0);
        Assert.Equal([MessageId.PointerLocked], _notices);
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("tray")]
    public async Task Paste_queued_before_a_return_types_nothing(string way)
    {
        var read = false;
        _clipboard = () =>
        {
            read = true;
            return Task.FromResult<string?>("b");
        };
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        var hold = Stall();
        _controller.Router.Move(1, 0);
        await Until(() => _link.Waiting);
        PressWithCtrlAlt(0x2F, 0x56);
        Return(way);
        hold.SetResult();

        await Until(() => _controller.Target is null);
        await Settled();
        Assert.False(read);
        Assert.DoesNotContain(KeyboardReports(Pad), report => report[2] != 0);
        Assert.Equal([MessageId.PointerLocked], _notices);
    }

    [Fact]
    public async Task Cut_and_skipped_are_reported_together()
    {
        await Paste("한" + new string('a', 5000));

        await Until(() => KeyboardReports(Pad).Count == 10001);
        await Settled();
        Assert.Equal([MessageId.PasteCutAndSkipped, MessageId.PointerLocked], _notices);
        Assert.Equal(["1", ""], _details);
    }

    private Task Paste(string? text) => Paste(() => Task.FromResult(text));

    private async Task Paste(Func<Task<string?>> clipboard)
    {
        _clipboard = clipboard;
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        PressWithCtrlAlt(0x2F, 0x56);
    }

    private async Task<TaskCompletionSource> StartSlowPaste(string text)
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Paste(() =>
        {
            _link.Hold = hold.Task;
            return Task.FromResult<string?>(text);
        });
        await Until(() => _link.Waiting);
        return hold;
    }

    private async Task<TaskCompletionSource> StartSlowSwitch()
    {
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true });
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _link.Hold = hold.Task;
        PressNext();
        await Until(() => _link.Waiting);
        return hold;
    }

    private TaskCompletionSource Stall()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _link.Hold = hold.Task;
        return hold;
    }

    private async Task<Action> StallOnKey()
    {
        PressNext();
        await Until(() => _controller.Target == Pad && MouseReports().Count == 2);
        var hold = Stall();
        _controller.Router.Key(0x1E, 0x41, true);
        await Until(() => _link.Waiting);
        return () =>
        {
            _link.Hold = Task.CompletedTask;
            hold.SetException(new IOException("gone"));
        };
    }

    private void Return(string way)
    {
        if (way == "shortcut") PressWithCtrlAlt(0x10, 0x51);
        if (way == "tray") _controller.ReturnLocal();
    }

    private Func<bool> WatchCapture()
    {
        var captured = false;
        _controller.Changed += () => captured |= _controller.Target is not null;
        return () => captured;
    }

    private async Task Settled()
    {
        PressWithCtrlAlt(0x46, 0x91);
        await Until(() => _notices.Contains(MessageId.PointerLocked));
    }

    private async Task PushBackForOneSecond()
    {
        for (var start = Environment.TickCount64; Environment.TickCount64 - start < 1000;)
        {
            _controller.Router.Move(-100, 0);
            await Task.Delay(10);
        }
    }

    private List<byte[]> KeyboardReports(string address) => _link.Sent
        .Where(sent => sent.Address == address && sent.ReportId == Hid.KeyboardId).Select(sent => sent.Report).ToList();

    private List<byte[]> MouseReports() =>
        _link.Sent.Where(sent => sent.ReportId == Hid.MouseId).Select(sent => sent.Report).ToList();

    private void PressNext() => PressWithCtrlAlt(0x3A, 0x14);

    private void PressWithCtrlAlt(int keyId, int virtualKey) => PressWithCtrlAlt(keyId, virtualKey, _controller.Router);

    private static void PressWithCtrlAlt(int keyId, int virtualKey, InputRouter router)
    {
        router.Key(0x1D, 0xA2, true);
        router.Key(0x38, 0xA4, true);
        router.Key(keyId, virtualKey, true);
        router.Key(keyId, virtualKey, false);
        router.Key(0x38, 0xA4, false);
        router.Key(0x1D, 0xA2, false);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private sealed class FakeLink : IHidLink
    {
        public ConcurrentQueue<(string Address, byte ReportId, byte[] Report)> Sent { get; } = new();
        public volatile bool FailNext;
        public volatile bool Waiting;
        public volatile Task Hold = Task.CompletedTask;
        public volatile byte HoldOnly;
        public Action? DuringDevicesRead;
        private IReadOnlyList<RemoteDevice> _devices = [new(Pad, "iPad"), new(Phone, "Phone")];
        public event Action? DevicesChanged;

        public IReadOnlyList<RemoteDevice> Devices
        {
            get
            {
                var devices = _devices;
                Interlocked.Exchange(ref DuringDevicesRead, null)?.Invoke();
                return devices;
            }
        }

        public async Task SendAsync(string address, byte reportId, byte[] report)
        {
            if (FailNext)
            {
                FailNext = false;
                throw new IOException("gone");
            }
            var hold = HoldOnly == 0 || HoldOnly == reportId ? Hold : Task.CompletedTask;
            Waiting = !hold.IsCompleted;
            await hold;
            Sent.Enqueue((address, reportId, report));
        }

        public void Disconnect(string address)
        {
            _devices = _devices.Where(device => device.Address != address).ToList();
            DevicesChanged?.Invoke();
        }
    }
}
