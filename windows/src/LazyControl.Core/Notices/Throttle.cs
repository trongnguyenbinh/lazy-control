namespace LazyControl.Core;

public sealed class Throttle : IDisposable
{
    private readonly TimeSpan _gap;
    private readonly TimeProvider _clock;
    private readonly Action _run;
    private readonly ITimer _timer;
    private readonly object _gate = new();
    private long? _ranAt;
    private bool _isWaiting;
    private bool _isDisposed;

    public Throttle(TimeSpan gap, TimeProvider clock, Action run)
    {
        _gap = gap;
        _clock = clock;
        _run = run;
        _timer = clock.CreateTimer(_ => RunLate(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Raise()
    {
        lock (_gate)
        {
            if (_isWaiting || _isDisposed) return;
            var wait = _ranAt is { } ranAt ? _gap - _clock.GetElapsedTime(ranAt) : TimeSpan.Zero;
            if (wait > TimeSpan.Zero)
            {
                _isWaiting = true;
                _timer.Change(wait, Timeout.InfiniteTimeSpan);
                return;
            }
            _ranAt = _clock.GetTimestamp();
        }
        _run();
    }

    public void Dispose()
    {
        lock (_gate) _isDisposed = true;
        _timer.Dispose();
    }

    private void RunLate()
    {
        lock (_gate)
        {
            if (_isDisposed) return;
            _isWaiting = false;
            _ranAt = _clock.GetTimestamp();
        }
        _run();
    }
}
