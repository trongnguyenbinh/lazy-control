namespace LazyControl.Core;

public sealed record ClipboardEntry(string Id, ClipboardContent Content, DateTimeOffset Time, string? Source, bool IsReceived = false)
{
    public override string ToString() => $"{Id}, {Content}";
}

public sealed class ClipboardHistory(TimeProvider time)
{
    private const int MaxEntries = 100;
    private const long MaxBytes = 67_108_864;
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);
    private readonly object _gate = new();
    private readonly List<ClipboardEntry> _entries = [];

    public event Action? Changed;

    public DateTimeOffset? NextExpiry
    {
        get
        {
            lock (_gate) return _entries.Count == 0 ? null : _entries.Min(entry => entry.Time) + Lifetime;
        }
    }

    public void Add(ClipboardContent content, string? source, bool isReceived = false)
    {
        if (!content.Fits) return;
        lock (_gate)
        {
            _entries.RemoveAll(IsExpired);
            var known = _entries.Find(entry => IsSame(entry.Content, content));
            if (known is not null) _entries.Remove(known);
            _entries.Insert(0, new(known?.Id ?? Guid.NewGuid().ToString("N"), content, time.GetUtcNow(), source, isReceived));
            while (_entries.Count > MaxEntries || _entries.Sum(entry => (long)entry.Content.Bytes.Length) > MaxBytes)
                _entries.RemoveAt(_entries.Count - 1);
        }
        Changed?.Invoke();
    }

    public IReadOnlyList<ClipboardEntry> Find(string search)
    {
        List<ClipboardEntry> entries;
        lock (_gate) entries = _entries.Where(entry => !IsExpired(entry)).ToList();
        return search.Length == 0
            ? entries
            : entries.Where(entry => entry.Content.Text?.Contains(search, StringComparison.OrdinalIgnoreCase) == true).ToList();
    }

    public ClipboardContent? Get(string id)
    {
        lock (_gate) return _entries.Find(entry => entry.Id == id && !IsExpired(entry))?.Content;
    }

    public void Remove(string id) => RemoveWhere(entry => entry.Id == id);

    public void Clear() => RemoveWhere(_ => true);

    public bool Clear(string newestId)
    {
        lock (_gate)
        {
            if (_entries.Count == 0 || _entries[0].Id != newestId) return false;
            _entries.Clear();
        }
        Changed?.Invoke();
        return true;
    }

    public void RemoveExpired() => RemoveWhere(IsExpired);

    private static bool IsSame(ClipboardContent one, ClipboardContent other) =>
        one.Type == other.Type && one.Bytes.AsSpan().SequenceEqual(other.Bytes);

    private void RemoveWhere(Predicate<ClipboardEntry> isRemoved)
    {
        int removed;
        lock (_gate) removed = _entries.RemoveAll(isRemoved);
        if (removed > 0) Changed?.Invoke();
    }

    private bool IsExpired(ClipboardEntry entry) => time.GetUtcNow() - entry.Time >= Lifetime;
}
