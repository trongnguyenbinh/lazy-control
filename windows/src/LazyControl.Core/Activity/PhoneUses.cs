namespace LazyControl.Core;

internal sealed class PhoneUses(TimeProvider clock, object gate, Action<string, DateTimeOffset> ended)
{
    private static readonly TimeSpan QuietTime = TimeSpan.FromMinutes(10);
    private readonly Dictionary<string, Pause?> _open = [];

    public bool Begin(string address)
    {
        var isNew = !_open.TryGetValue(address, out var pause);
        pause?.End?.Dispose();
        _open[address] = null;
        return isNew;
    }

    public void Leave(string address)
    {
        if (!_open.TryGetValue(address, out var earlier) || earlier is not null) return;
        var pause = new Pause(clock.GetUtcNow());
        _open[address] = pause;
        pause.End = clock.CreateTimer(_ => EndAfter(address, pause), null, QuietTime, Timeout.InfiniteTimeSpan);
    }

    public void EndWhere(Func<string, bool> isOver)
    {
        foreach (var address in _open.Keys.Where(isOver).ToList()) End(address);
    }

    private void EndAfter(string address, Pause pause)
    {
        lock (gate)
            if (_open.GetValueOrDefault(address) == pause) End(address);
    }

    private void End(string address)
    {
        if (!_open.Remove(address, out var pause)) return;
        pause?.End?.Dispose();
        ended(address, pause?.Since ?? clock.GetUtcNow());
    }

    private sealed class Pause(DateTimeOffset since)
    {
        public DateTimeOffset Since => since;
        public ITimer? End { get; set; }
    }
}
