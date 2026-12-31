namespace LazyControl.Core;

public sealed class ActivityLog(TimeProvider clock)
{
    private const int MaxEntries = 500;
    private static readonly TimeSpan JoinWindow = TimeSpan.FromMinutes(5);
    private readonly object _gate = new();
    private readonly List<ActivityEntry> _entries = [];
    private long _lastNumber;

    public IReadOnlyList<ActivityEntry> Entries
    {
        get
        {
            lock (_gate) return [.. _entries];
        }
    }

    public event Action? Changed;
    public event Action<ActivityEntry>? Added;

    public long Add(ActivityEntry entry)
    {
        long number;
        lock (_gate)
        {
            var hasOwnTime = entry.Time != default;
            var time = hasOwnTime ? entry.Time : clock.GetUtcNow();
            var added = entry with { Number = ++_lastNumber, Time = time, Since = time };
            var repeated = _entries.FindIndex(added.IsLike);
            if (repeated >= 0 && added.Repeats(_entries[repeated], JoinWindow))
            {
                added = added.After(_entries[repeated]);
                _entries.RemoveAt(repeated);
            }
            var place = hasOwnTime ? _entries.FindIndex(earlier => earlier.Time <= added.Time) : 0;
            _entries.Insert(place < 0 ? _entries.Count : place, added);
            if (_entries.Count > MaxEntries) _entries.RemoveAt(MaxEntries);
            number = added.Number;
        }
        Changed?.Invoke();
        Added?.Invoke(entry);
        return number;
    }

    public void Correct(long number, ActivityEvent what)
    {
        lock (_gate)
        {
            var place = _entries.FindIndex(entry => entry.Number == number);
            if (place < 0) return;
            _entries[place] = _entries[place] with { Event = what };
        }
        Changed?.Invoke();
    }

    public void Clear()
    {
        lock (_gate)
        {
            if (_entries.Count == 0) return;
            _entries.Clear();
        }
        Changed?.Invoke();
    }
}
