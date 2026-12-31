namespace LazyControl.Core;

public enum MouseAction { Move, Button, Wheel, Pan }

public readonly record struct KeyStroke(int KeyId, int VirtualKey, bool Down)
{
    private const uint Extended = 0x01, Injected = 0x10, Released = 0x80;

    public static KeyStroke? Decode(uint virtualKey, uint scan, uint flags) => (flags & Injected) != 0
        ? null
        : new(KeyMap.Id((int)scan, (flags & Extended) != 0), (int)virtualKey, (flags & Released) == 0);
}

public readonly record struct MouseInput(MouseAction Action, int X = 0, int Y = 0, int Dx = 0, int Dy = 0,
    MouseButtons Button = MouseButtons.None, bool Down = false, int Delta = 0)
{
    private const uint Injected = 0x01;
    private const int MouseMove = 0x0200, LeftDown = 0x0201, LeftUp = 0x0202, RightDown = 0x0204, RightUp = 0x0205,
        MiddleDown = 0x0207, MiddleUp = 0x0208, WheelVertical = 0x020A, SideDown = 0x020B, SideUp = 0x020C, WheelHorizontal = 0x020E;
    private const int BackButton = 1;

    public static MouseInput? Decode(int message, int x, int y, uint data, uint flags, int cursorX, int cursorY)
    {
        if ((flags & Injected) != 0) return null;
        var high = (short)(data >> 16);
        return message switch
        {
            MouseMove => new(MouseAction.Move, x, y, x - cursorX, y - cursorY),
            LeftDown or LeftUp => Press(MouseButtons.Left, message == LeftDown),
            RightDown or RightUp => Press(MouseButtons.Right, message == RightDown),
            MiddleDown or MiddleUp => Press(MouseButtons.Middle, message == MiddleDown),
            SideDown or SideUp => Press(high == BackButton ? MouseButtons.Back : MouseButtons.Forward, message == SideDown),
            WheelVertical => new(MouseAction.Wheel, Delta: high),
            WheelHorizontal => new(MouseAction.Pan, Delta: high),
            _ => null
        };
    }

    private static MouseInput Press(MouseButtons button, bool down) => new(MouseAction.Button, Button: button, Down: down);
}

public sealed class HookInput(InputRouter router, Action<int, int> localMoved, Action returnLocal, Action<StatusMessage> report)
{
    private bool _inputFailed;
    private bool _refreshFailed;

    public bool Key(KeyStroke? stroke) =>
        stroke is { } key && Guard(() => router.Key(key.KeyId, key.VirtualKey, key.Down));

    public bool Mouse(MouseInput? input) => input is { } mouse && Guard(() => Handle(mouse));

    public void Refreshed() => _refreshFailed = false;

    public void RefreshFailed(string reason)
    {
        if (_refreshFailed) return;
        _refreshFailed = true;
        report(new(MessageId.HookRefreshFailed, reason));
    }

    public void Lost()
    {
        var remote = router.Remote;
        if (remote) returnLocal();
        router.Reset();
        if (remote) report(new(MessageId.HookLost));
    }

    private bool Handle(MouseInput mouse)
    {
        switch (mouse.Action)
        {
            case MouseAction.Button: return router.Button(mouse.Button, mouse.Down);
            case MouseAction.Wheel: return router.Wheel(mouse.Delta, false);
            case MouseAction.Pan: return router.Wheel(mouse.Delta, true);
            default:
                if (router.Remote) return router.Move(mouse.Dx, mouse.Dy);
                localMoved(mouse.X, mouse.Y);
                return false;
        }
    }

    private bool Guard(Func<bool> handle)
    {
        var remote = router.Remote;
        try
        {
            return handle();
        }
        catch (Exception error)
        {
            if (remote) returnLocal();
            if (!_inputFailed) report(new(MessageId.InputFailed, error.GetType().Name));
            _inputFailed = true;
            return false;
        }
    }
}
