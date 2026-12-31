namespace LazyControl.Core;

public enum EventKind { Keyboard, Consumer, Mouse, Enter, Leave, Next, Rotate, ToggleLock, Paste, EdgeReached, Reclaim }

public readonly record struct InputEvent(EventKind Kind, byte[]? Report = null,
    MouseButtons Buttons = MouseButtons.None, int Dx = 0, int Dy = 0, int Wheel = 0, int Pan = 0,
    string? Address = null, double Fraction = InputEvent.MidEdge, bool IsAbandoned = false,
    bool IsPress = false)
{
    internal const double MidEdge = 0.5;

    public static InputEvent Mouse(MouseButtons buttons, int dx, int dy, int wheel = 0, int pan = 0) =>
        new(EventKind.Mouse, Buttons: buttons, Dx: dx, Dy: dy, Wheel: wheel, Pan: pan);

    internal bool IsMovement => Kind == EventKind.Mouse && (Dx != 0 || Dy != 0 || Wheel != 0 || Pan != 0);
    internal bool AsksForDevice => IsPress || Kind == EventKind.Next;
    internal bool IsCancelledByReturn => Kind is EventKind.Enter or EventKind.Next or EventKind.Rotate or EventKind.Paste
        or EventKind.EdgeReached;
}

public sealed class EventQueue
{
    private readonly LinkedList<InputEvent> _events = new();
    private readonly SemaphoreSlim _ready = new(0);

    public bool ReturnPending => IsWaiting(EventKind.Leave);

    public bool SwitchPending => IsWaiting(EventKind.Next);

    public void Enqueue(InputEvent next)
    {
        lock (_events)
        {
            if (next.IsMovement && _events.Last is { } last
                && last.Value.IsMovement && last.Value.Buttons == next.Buttons)
            {
                last.Value = last.Value with
                {
                    Dx = last.Value.Dx + next.Dx,
                    Dy = last.Value.Dy + next.Dy,
                    Wheel = last.Value.Wheel + next.Wheel,
                    Pan = last.Value.Pan + next.Pan
                };
                return;
            }
            _events.AddLast(next);
        }
        _ready.Release();
    }

    public async Task<InputEvent> DequeueAsync(CancellationToken cancellationToken)
    {
        await _ready.WaitAsync(cancellationToken);
        lock (_events)
        {
            var first = _events.First!.Value;
            _events.RemoveFirst();
            return first;
        }
    }

    public void DropMotion()
    {
        lock (_events)
            for (var node = _events.First; node is not null; node = node.Next)
                if (node.Value.Kind == EventKind.Mouse) node.Value = node.Value with { Dx = 0, Dy = 0 };
    }

    private bool IsWaiting(EventKind kind)
    {
        lock (_events) return _events.Any(waiting => waiting.Kind == kind);
    }
}
