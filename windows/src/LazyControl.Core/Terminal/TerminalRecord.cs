using System.Text;
using System.Text.Json;

namespace LazyControl.Core;

public readonly record struct TerminalStart(long Number, TerminalRefusal? Refusal);

public sealed class TerminalRecord
{
    private const int MaxEntries = 1000;
    private const int MaxBytes = 524_288;
    private const string First = "[\n", Between = ",\n", Last = "\n]\n";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);
    private static readonly TimeSpan JoinTime = TimeSpan.FromHours(1);
    private static readonly TimeSpan ShortCount = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongCount = TimeSpan.FromHours(1);
    private static readonly TimeSpan RepeatWriteTime = TimeSpan.FromSeconds(10);
    private readonly string _path;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private List<TerminalRecordEntry> _entries = [];
    private bool _isLoaded;
    private bool _isBehind;
    private long _lastNumber;
    private long _writtenAt;

    public TerminalRecord(string path, TimeProvider clock)
    {
        _path = path;
        _clock = clock;
        IsUnwritable = !TryLoad();
    }

    public event Action? Changed;

    public bool WasDamaged { get; private set; }

    public bool IsUnwritable { get; private set; }

    public IReadOnlyList<TerminalRecordEntry> Entries
    {
        get
        {
            lock (_gate) return _entries.Where(entry => !entry.IsOlderThan(Lifetime, _clock.GetUtcNow())).ToList();
        }
    }

    public TerminalStart Begin(string device, string name, Func<TerminalLoad, TerminalRefusal?> refusalFor)
    {
        TerminalRecordEntry entry;
        lock (_gate)
        {
            TryLoad();
            if (refusalFor(LoadOf(device, name)) is { } refusal) return new(0, refusal);
            entry = EntryOf(TerminalRecordKind.Terminal, device, name) with { IsOpen = true };
            if (!TryAdd(entry, keepsUnwritten: false)) return new(0, TerminalRefusal.NoRecord);
        }
        Changed?.Invoke();
        return new(entry.Number, null);
    }

    public void End(long number)
    {
        lock (_gate)
        {
            var place = _entries.FindIndex(entry => entry.Number == number && entry.IsOpen);
            if (place < 0) return;
            var open = _entries[place];
            _entries[place] = open with { IsOpen = false, End = _clock.GetUtcNow() };
            if (!TryWrite()) _entries[_entries.FindIndex(entry => entry.Number == number)] = open with { IsOpen = false };
        }
        Changed?.Invoke();
    }

    public bool Add(TerminalRecordKind kind, string device, string name)
    {
        bool isWritten;
        var takesEffectAtOnce = kind is TerminalRecordKind.Stopped or TerminalRecordKind.PermissionRemoved;
        lock (_gate) isWritten = TryAdd(EntryOf(kind, device, name), takesEffectAtOnce);
        Changed?.Invoke();
        return isWritten;
    }

    public void Refused(string device, string name)
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            var place = _entries.FindLastIndex(entry => entry.Kind == TerminalRecordKind.Refused && entry.IsAbout(device, name)
                && entry.IsWithin(JoinTime, now));
            if (place < 0) TryAdd(EntryOf(TerminalRecordKind.Refused, device, name) with { Last = now, Times = 1 }, keepsUnwritten: true);
            else
            {
                _entries[place] = _entries[place].Repeated(now);
                _isBehind = true;
                if (_clock.GetElapsedTime(_writtenAt) >= RepeatWriteTime) TryWrite();
            }
        }
        Changed?.Invoke();
    }

    public bool Clear()
    {
        bool isCleared;
        lock (_gate)
        {
            TryLoad();
            var before = _entries;
            _entries = [.. before.Where(entry => entry.IsOpen), new(TerminalRecordKind.Cleared, null, _clock.GetUtcNow()) { Number = ++_lastNumber }];
            isCleared = _isLoaded && TryWrite();
            if (!isCleared) _entries = before;
        }
        Changed?.Invoke();
        return isCleared;
    }

    public void Save()
    {
        lock (_gate)
            if (_isBehind) TryWrite();
    }

    private TerminalLoad LoadOf(string device, string name)
    {
        var now = _clock.GetUtcNow();
        var begun = _entries.Where(entry => entry.Kind == TerminalRecordKind.Terminal && entry.IsAbout(device, name)).ToList();
        return new(_entries.Count(entry => entry.IsOpen), begun.Count(entry => entry.IsWithin(ShortCount, now)),
            begun.Count(entry => entry.IsWithin(LongCount, now)));
    }

    private TerminalRecordEntry EntryOf(TerminalRecordKind kind, string device, string name) =>
        new(kind, TerminalRecordEntry.Named(name), _clock.GetUtcNow()) { Number = ++_lastNumber, Device = device };

    private bool TryAdd(TerminalRecordEntry entry, bool keepsUnwritten)
    {
        _entries.Add(entry);
        if (TryWrite()) return true;
        if (!keepsUnwritten) _entries.Remove(entry);
        return false;
    }

    private bool TryWrite()
    {
        _writtenAt = _clock.GetTimestamp();
        try
        {
            EnsureLoaded();
            var (kept, content) = Limited();
            SafeFile.Write(_path, content);
            _entries = kept;
            IsUnwritable = _isBehind = false;
        }
        catch (Exception error) when (IsFileError(error))
        {
            IsUnwritable = _isBehind = true;
        }
        return !IsUnwritable;
    }

    private (List<TerminalRecordEntry> Kept, string Content) Limited()
    {
        var now = _clock.GetUtcNow();
        var kept = _entries.Where(entry => !entry.IsOlderThan(Lifetime, now)).Select(entry => (Entry: entry, Json: entry.ToJson())).ToList();
        var bytes = First.Length + Last.Length + kept.Sum(line => SizeOf(line.Json));
        var count = kept.Count;
        kept.RemoveAll(line =>
        {
            if (line.Entry.IsOpen || count <= MaxEntries && bytes <= MaxBytes) return false;
            count--;
            bytes -= SizeOf(line.Json);
            return true;
        });
        return (kept.Select(line => line.Entry).ToList(), First + string.Join(Between, kept.Select(line => line.Json)) + Last);
    }

    private static int SizeOf(string json) => Encoding.UTF8.GetByteCount(json) + Between.Length;

    private bool TryLoad()
    {
        try
        {
            EnsureLoaded();
            return true;
        }
        catch (Exception error) when (IsFileError(error))
        {
            return false;
        }
    }

    private void EnsureLoaded()
    {
        if (_isLoaded) return;
        _entries.InsertRange(0, Load().Select(entry => entry with { Number = ++_lastNumber }));
        _isLoaded = true;
    }

    private List<TerminalRecordEntry> Load()
    {
        try
        {
            if (new FileInfo(_path).Length > MaxBytes) throw new JsonException();
            var saved = JsonSerializer.Deserialize<List<JsonElement>>(File.ReadAllText(_path)) ?? throw new JsonException();
            var entries = saved.Select(TerminalRecordEntry.Read).OfType<TerminalRecordEntry>().ToList();
            if (entries.Count < saved.Count) KeepCopy();
            return entries;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (JsonException)
        {
            KeepCopy();
            return [];
        }
    }

    private void KeepCopy()
    {
        File.Copy(_path, _path + ".bad", overwrite: true);
        WasDamaged = true;
    }

    private static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException;
}
