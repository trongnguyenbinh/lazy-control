namespace LazyControl.Core;

public sealed class RateLimit(int max, TimeSpan span, TimeProvider clock)
{
    private readonly Queue<long> _counted = [];

    public TimeSpan Wait
    {
        get
        {
            Forget();
            return _counted.Count < max ? TimeSpan.Zero : span - clock.GetElapsedTime(_counted.Peek());
        }
    }

    public bool TryCount()
    {
        if (Wait > TimeSpan.Zero) return false;
        _counted.Enqueue(clock.GetTimestamp());
        return true;
    }

    public void Clear() => _counted.Clear();

    private void Forget()
    {
        while (_counted.TryPeek(out var first) && clock.GetElapsedTime(first) >= span) _counted.Dequeue();
    }
}
