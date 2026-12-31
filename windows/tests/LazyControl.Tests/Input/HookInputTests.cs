using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class HookInputTests
{
    private readonly List<StatusMessage> _reports = [];
    private int _returns;

    [Theory]
    [InlineData(0x41u, 0x1Eu, 0x00u, 0x1E, true)]
    [InlineData(0x41u, 0x1Eu, 0x80u, 0x1E, false)]
    [InlineData(0xA3u, 0x1Du, 0x01u, 0x1001D, true)]
    [InlineData(0xA3u, 0x1Du, 0x81u, 0x1001D, false)]
    [InlineData(0x41u, 0x1Eu, 0x20u, 0x1E, true)]
    public void Decodes_a_key(uint virtualKey, uint scan, uint flags, int keyId, bool down) =>
        Assert.Equal(new KeyStroke(keyId, (int)virtualKey, down), KeyStroke.Decode(virtualKey, scan, flags));

    [Theory]
    [InlineData(0x10u)]
    [InlineData(0x12u)]
    [InlineData(0x90u)]
    public void Ignores_a_simulated_key(uint flags) => Assert.Null(KeyStroke.Decode(0x41, 0x1E, flags));

    [Theory]
    [InlineData(0x0201, 0u, MouseButtons.Left, true)]
    [InlineData(0x0202, 0u, MouseButtons.Left, false)]
    [InlineData(0x0204, 0u, MouseButtons.Right, true)]
    [InlineData(0x0205, 0u, MouseButtons.Right, false)]
    [InlineData(0x0207, 0u, MouseButtons.Middle, true)]
    [InlineData(0x0208, 0u, MouseButtons.Middle, false)]
    [InlineData(0x020B, 0x00010000u, MouseButtons.Back, true)]
    [InlineData(0x020C, 0x00010000u, MouseButtons.Back, false)]
    [InlineData(0x020B, 0x00020000u, MouseButtons.Forward, true)]
    [InlineData(0x020C, 0x00020000u, MouseButtons.Forward, false)]
    public void Decodes_a_button(int message, uint data, MouseButtons button, bool down) =>
        Assert.Equal(new MouseInput(MouseAction.Button, Button: button, Down: down), Decode(message, data));

    [Theory]
    [InlineData(0x020A, 0x00780000u, MouseAction.Wheel, 120)]
    [InlineData(0x020A, 0xFF880000u, MouseAction.Wheel, -120)]
    [InlineData(0x020E, 0x00780000u, MouseAction.Pan, 120)]
    [InlineData(0x020E, 0xFF880000u, MouseAction.Pan, -120)]
    public void Decodes_a_wheel(int message, uint data, MouseAction action, int delta) =>
        Assert.Equal(new MouseInput(action, Delta: delta), Decode(message, data));

    [Fact]
    public void Decodes_movement_from_the_pointer_position() => Assert.Equal(
        new MouseInput(MouseAction.Move, X: 103, Y: -5, Dx: 3, Dy: -7),
        MouseInput.Decode(0x0200, 103, -5, 0, 0, 100, 2));

    [Theory]
    [InlineData(0x0200, 0x01u)]
    [InlineData(0x0201, 0x03u)]
    [InlineData(0x0203, 0x00u)]
    public void Ignores_simulated_and_unknown_mouse_messages(int message, uint flags) =>
        Assert.Null(MouseInput.Decode(message, 0, 0, 0, flags, 0, 0));

    [Fact]
    public void Movement_goes_to_the_edge_check_locally_and_to_the_device_remotely()
    {
        var events = new List<InputEvent>();
        var local = new List<(int, int)>();
        var router = new InputRouter(events.Add);
        var input = new HookInput(router, (x, y) => local.Add((x, y)), Return, _reports.Add);

        Assert.False(input.Mouse(new(MouseAction.Move, 10, 20, 1, 2)));
        router.SetRemote(true);
        Assert.True(input.Mouse(new(MouseAction.Move, 11, 22, 1, 2)));

        Assert.Equal([(10, 20)], local);
        Assert.Equal((1, 2), (events.Single().Dx, events.Single().Dy));
    }

    [Fact]
    public void Failure_returns_input_and_is_reported_once_without_the_error_text()
    {
        InputRouter router = null!;
        router = new InputRouter(_ => throw new InvalidOperationException("typed secret"));
        var input = new HookInput(router, (_, _) => { }, () => { Return(); router.SetRemote(false); }, _reports.Add);

        for (var i = 0; i < 2; i++)
        {
            router.SetRemote(true);
            Assert.False(input.Key(new(0x1E, 0x41, true)));
            Assert.False(router.Remote);
            router.Reset();
        }

        Assert.Equal(2, _returns);
        Assert.Equal([new StatusMessage(MessageId.InputFailed, "InvalidOperationException")], _reports);
    }

    [Fact]
    public void Failure_while_local_does_not_ask_to_return()
    {
        var input = new HookInput(new InputRouter(_ => { }), (_, _) => throw new InvalidOperationException(), Return, _reports.Add);

        Assert.False(input.Mouse(new(MouseAction.Move, 10, 20, 1, 2)));
        Assert.False(input.Mouse(new(MouseAction.Move, 10, 20, 1, 2)));

        Assert.Equal(0, _returns);
        Assert.Single(_reports);
    }

    [Fact]
    public void Failed_refresh_is_reported_once_until_one_succeeds()
    {
        var input = new HookInput(new InputRouter(_ => { }), (_, _) => { }, Return, _reports.Add);

        input.RefreshFailed("denied");
        input.RefreshFailed("denied");
        Assert.Equal([new StatusMessage(MessageId.HookRefreshFailed, "denied")], _reports);

        input.Refreshed();
        input.RefreshFailed("denied");
        Assert.Equal(2, _reports.Count);
    }

    [Fact]
    public void Lost_hook_while_remote_returns_input_and_says_so()
    {
        var router = new InputRouter(_ => { });
        var input = new HookInput(router, (_, _) => { }, () => { Return(); router.SetRemote(false); }, _reports.Add);
        router.SetRemote(true);

        input.Lost();

        Assert.False(router.Remote);
        Assert.Equal(1, _returns);
        Assert.Equal([new StatusMessage(MessageId.HookLost)], _reports);
    }

    [Fact]
    public void Lost_hook_while_local_forgets_keys_whose_release_was_missed()
    {
        var events = new List<InputEvent>();
        var input = new HookInput(new InputRouter(events.Add), (_, _) => { }, Return, _reports.Add);
        input.Key(new(0x1D, 0xA2, true));
        input.Key(new(0x38, 0xA4, true));

        input.Lost();

        Assert.False(input.Key(new(0x3A, 0x14, true)));
        Assert.Empty(events);
        Assert.Equal(0, _returns);
        Assert.Empty(_reports);
    }

    private static MouseInput? Decode(int message, uint data) => MouseInput.Decode(message, 50, 60, data, 0, 0, 0);

    private void Return() => _returns++;
}
