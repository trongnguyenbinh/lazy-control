using LazyControl.Core;

namespace LazyControl;

public sealed class HistoryExpiry : IDisposable
{
    private static readonly TimeSpan Shortest = TimeSpan.FromMilliseconds(1);
    private readonly ClipboardHistory _history;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;

    public HistoryExpiry(ClipboardHistory history, TimeProvider time)
    {
        _history = history;
        _time = time;
        _timer = time.CreateTimer(_ => RemoveExpired(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        history.Changed += Arm;
        Arm();
    }

    public void Dispose()
    {
        _history.Changed -= Arm;
        _timer.Dispose();
    }

    public void RemoveExpired()
    {
        _history.RemoveExpired();
        Arm();
    }

    private void Arm()
    {
        lock (_timer)
        {
            var wait = _history.NextExpiry - _time.GetUtcNow();
            _timer.Change(wait is not { } left ? Timeout.InfiniteTimeSpan : left > Shortest ? left : Shortest, Timeout.InfiniteTimeSpan);
        }
    }
}
