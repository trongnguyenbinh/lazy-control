namespace LazyControl.Core;

internal sealed class RecentPhone : IDisposable
{
    private static readonly TimeSpan OfferTime = TimeSpan.FromMinutes(10);
    private readonly ITimer _timer;
    private volatile string? _address;

    public RecentPhone(TimeProvider clock, Action expired) => _timer = clock.CreateTimer(_ =>
    {
        _address = null;
        expired();
    }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    public string? Address => _address;

    public void Started() => _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    public void Ended(string address)
    {
        _address = address;
        _timer.Change(OfferTime, Timeout.InfiniteTimeSpan);
    }

    public void Dispose() => _timer.Dispose();
}
