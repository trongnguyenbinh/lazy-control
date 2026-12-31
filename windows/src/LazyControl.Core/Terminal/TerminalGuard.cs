namespace LazyControl.Core;

public enum GuardStep { CarryOut, CountDown, Refuse }

public readonly record struct GuardAnswer(GuardStep Step, int Seconds = 0);

public sealed class TerminalGuard(TimeProvider clock)
{
    private const int CountdownSeconds = 10;
    private static readonly TimeSpan AfterControl = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan TypingAfterControl = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PressLife = TimeSpan.FromSeconds(1);
    private readonly object _gate = new();
    private bool _isControlled;
    private long? _controlEndedAt;
    private long? _realPressAt;

    public bool TakesTyping
    {
        get
        {
            lock (_gate) return !_isControlled && RestOf(TypingAfterControl) == TimeSpan.Zero;
        }
    }

    public void SetControlled(bool isControlled)
    {
        lock (_gate)
        {
            if (_isControlled && !isControlled) _controlEndedAt = clock.GetTimestamp();
            _isControlled = isControlled;
        }
    }

    public void Pressed(bool isInjected)
    {
        lock (_gate) _realPressAt = isInjected ? null : clock.GetTimestamp();
    }

    public GuardAnswer Ask()
    {
        lock (_gate)
        {
            var rest = _isControlled ? AfterControl : RestOf(AfterControl);
            if (rest > TimeSpan.Zero) return new(GuardStep.Refuse, (int)Math.Ceiling(rest.TotalSeconds));
            return _realPressAt is { } at && clock.GetElapsedTime(at) <= PressLife
                ? new(GuardStep.CarryOut)
                : new(GuardStep.CountDown, CountdownSeconds);
        }
    }

    private TimeSpan RestOf(TimeSpan wait)
    {
        if (_controlEndedAt is not { } ended) return TimeSpan.Zero;
        var rest = wait - clock.GetElapsedTime(ended);
        return rest > TimeSpan.Zero ? rest : TimeSpan.Zero;
    }
}
