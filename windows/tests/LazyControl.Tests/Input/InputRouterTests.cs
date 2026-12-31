using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class InputRouterTests
{
    private const int A = 0x1E, Ctrl = 0x1D, Alt = 0x38, Q = 0x10, CapsLock = 0x3A;
    private readonly List<InputEvent> _events = [];
    private readonly InputRouter _router;

    public InputRouterTests() => _router = new InputRouter(_events.Add);

    [Fact]
    public void Local_keys_stay_on_the_pc()
    {
        Assert.False(_router.Key(A, 0x41, true));
        Assert.False(_router.Key(A, 0x41, false));
        Assert.Empty(_events);
    }

    [Fact]
    public void Key_held_on_the_pc_is_released_on_the_pc_after_switching()
    {
        _router.Key(A, 0x41, true);
        _router.SetRemote(true);

        Assert.False(_router.Key(A, 0x41, true));
        Assert.False(_router.Key(A, 0x41, false));
        Assert.Empty(_events);
        Assert.True(_router.Key(A, 0x41, true));
    }

    [Fact]
    public void Key_held_on_the_device_never_reaches_the_pc()
    {
        _router.SetRemote(true);
        _router.Key(A, 0x41, true);
        _router.SetRemote(false);

        Assert.True(_router.Key(A, 0x41, true));
        Assert.True(_router.Key(A, 0x41, false));
        Assert.Single(_events);
        Assert.False(_router.Key(A, 0x41, true));
    }

    [Fact]
    public void Emergency_hotkey_returns_at_once()
    {
        _router.SetRemote(true);
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);

        Assert.True(_router.Key(Q, 0x51, true));

        Assert.False(_router.Remote);
        Assert.Equal(EventKind.Leave, _events[^1].Kind);
        Assert.False(_router.Key(A, 0x41, true));
    }

    [Fact]
    public void Emergency_hotkey_belongs_to_pc_apps_while_local()
    {
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);

        Assert.False(_router.Key(Q, 0x51, true));
    }

    [Fact]
    public void Next_hotkey_works_from_the_pc_and_is_not_typed()
    {
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);

        Assert.True(_router.Key(CapsLock, 0x14, true));
        Assert.True(_router.Key(CapsLock, 0x14, false));
        Assert.Equal(EventKind.Next, Assert.Single(_events).Kind);
    }

    [Fact]
    public void Media_key_sends_press_and_release()
    {
        _router.SetRemote(true);
        _router.Key(KeyMap.Id(0x30, true), 0xAF, true);
        _router.Key(KeyMap.Id(0x30, true), 0xAF, false);

        Assert.Equal(2, _events.Count);
        Assert.Equal(Hid.Consumer(0xE9), _events[0].Report);
        Assert.Equal(Hid.Consumer(0), _events[1].Report);
    }

    [Fact]
    public void Hotkey_releases_a_held_button_and_media_key_on_the_device()
    {
        _router.SetRemote(true);
        _router.Button(MouseButtons.Left, true);
        _router.Key(KeyMap.Id(0x30, true), 0xAF, true);
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);
        _events.Clear();

        _router.Key(0x46, 0x91, true);

        Assert.Equal([EventKind.Keyboard, EventKind.Mouse, EventKind.Consumer, EventKind.ToggleLock],
            _events.Select(sent => sent.Kind));
        Assert.Equal(MouseButtons.None, _events[1].Buttons);
        Assert.Equal(Hid.Consumer(0), _events[2].Report);
    }

    [Theory]
    [InlineData(0x91)]
    [InlineData(0x03)]
    public void Scroll_lock_is_recognised_when_windows_reports_break(int virtualKey)
    {
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);

        Assert.True(_router.Key(0x46, virtualKey, true));

        Assert.Equal(EventKind.ToggleLock, _events.Single().Kind);
    }

    [Fact]
    public void Break_key_is_not_the_lock_shortcut()
    {
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);

        Assert.False(_router.Key(KeyMap.Id(0x46, true), 0x03, true));

        Assert.Empty(_events);
    }

    [Fact]
    public void Secure_attention_keys_release_the_device_and_leave()
    {
        _router.SetRemote(true);
        _router.Button(MouseButtons.Left, true);
        _router.Key(KeyMap.Id(0x30, true), 0xAF, true);
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);
        _events.Clear();

        Assert.False(_router.Key(KeyMap.Id(0x53, true), 0x2E, true));

        Assert.False(_router.Remote);
        Assert.Equal([EventKind.Keyboard, EventKind.Mouse, EventKind.Consumer, EventKind.Leave],
            _events.Select(sent => sent.Kind));
        Assert.Equal(new byte[8], _events[0].Report);
        Assert.Equal(MouseButtons.None, _events[1].Buttons);
        Assert.Equal(new byte[2], _events[2].Report);
        Assert.False(_router.Key(CapsLock, 0x14, true));
        Assert.Equal(4, _events.Count);
    }

    [Theory]
    [InlineData(CapsLock, 0x14)]
    [InlineData(0x46, 0x91)]
    public void Secure_attention_keys_leave_no_stale_modifiers_while_local(int key, int virtualKey)
    {
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);

        Assert.False(_router.Key(KeyMap.Id(0x53, true), 0x2E, true));

        Assert.False(_router.Key(key, virtualKey, true));
        Assert.Empty(_events);
    }

    [Fact]
    public void Altgr_with_q_is_not_the_emergency_hotkey()
    {
        _router.SetRemote(true);
        _router.Key(KeyMap.Id(0x21D, false), 0xA2, true);
        _router.Key(KeyMap.Id(Alt, true), 0xA5, true);

        Assert.True(_router.Key(Q, 0x51, true));

        Assert.True(_router.Remote);
        Assert.DoesNotContain(_events, sent => sent.Kind == EventKind.Leave);
    }

    [Fact]
    public void Reset_forgets_held_keys()
    {
        _router.Key(Ctrl, 0xA2, true);
        _router.Key(Alt, 0xA4, true);
        _router.Button(MouseButtons.Left, true);

        _router.Reset();

        Assert.False(_router.Dragging);
        Assert.False(_router.Key(CapsLock, 0x14, true));
        Assert.Empty(_events);
    }

    [Fact]
    public void Movement_stays_on_the_pc_while_local()
    {
        Assert.False(_router.Move(3, -2));
        Assert.Empty(_events);
    }

    [Fact]
    public void Movement_goes_to_the_device_while_remote()
    {
        _router.SetRemote(true);

        Assert.True(_router.Move(3, -2));

        var move = Assert.Single(_events);
        Assert.Equal(EventKind.Mouse, move.Kind);
        Assert.Equal(3, move.Dx);
        Assert.Equal(-2, move.Dy);
    }

    [Fact]
    public void Button_held_on_the_device_never_reaches_the_pc()
    {
        _router.SetRemote(true);
        Assert.True(_router.Button(MouseButtons.Left, true));
        _router.SetRemote(false);

        Assert.True(_router.Button(MouseButtons.Left, false));
        Assert.Single(_events);
        Assert.False(_router.Button(MouseButtons.Left, true));
    }

    [Fact]
    public void Button_held_on_the_pc_is_released_on_the_pc_after_switching()
    {
        Assert.False(_router.Button(MouseButtons.Left, true));
        _router.SetRemote(true);

        Assert.False(_router.Button(MouseButtons.Left, false));
        Assert.Empty(_events);
        Assert.True(_router.Button(MouseButtons.Left, true));
    }

    [Fact]
    public void Small_wheel_steps_add_up()
    {
        _router.SetRemote(true);
        _router.Wheel(40, false);
        _router.Wheel(40, false);
        Assert.Empty(_events);
        _router.Wheel(40, false);
        Assert.Equal(1, Assert.Single(_events).Wheel);
    }

    [Fact]
    public void Button_pressed_on_the_pc_counts_as_dragging()
    {
        _router.Button(MouseButtons.Left, true);
        Assert.True(_router.Dragging);
        _router.Button(MouseButtons.Left, false);
        Assert.False(_router.Dragging);
    }

    [Fact]
    public void Capture_is_refused_when_not_allowed()
    {
        Assert.False(_router.TryCapture(() => false));
        Assert.False(_router.Remote);
        Assert.True(_router.TryCapture(() => true));
        Assert.True(_router.Remote);
    }

    [Fact]
    public void Return_gives_input_to_the_pc_and_reports_it()
    {
        _router.SetRemote(true);
        _router.Return();

        Assert.False(_router.Remote);
        Assert.Equal(EventKind.Leave, Assert.Single(_events).Kind);
    }
}
