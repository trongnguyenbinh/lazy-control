using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public enum ShowRule { Show, ListOnly, Hide }

public sealed record NoticeApp(string Id, string Name);

public sealed class NoticeRules
{
    private const int MaxApps = 500;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    private readonly string _path;
    private readonly object _gate = new();
    private readonly Dictionary<string, NoticeApp> _hidden = [];
    private readonly Dictionary<string, (NoticeApp App, ShowRule Rule)> _ruled = [];
    private volatile bool _isDamaged;

    public NoticeRules(string path)
    {
        _path = path;
        try
        {
            Load();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _isDamaged = true;
            KeepCopy();
        }
    }

    public bool IsDamaged => _isDamaged;

    public event Action? Changed;

    public IReadOnlyList<NoticeApp> Hidden
    {
        get
        {
            lock (_gate) return [.. _hidden.Values];
        }
    }

    public IReadOnlyList<NoticeApp> Ruled
    {
        get
        {
            lock (_gate) return [.. _ruled.Values.Select(entry => entry.App)];
        }
    }

    public bool Hides(string appId, string name)
    {
        lock (_gate) return _isDamaged || _hidden.ContainsKey(appId) || _hidden.Values.Any(app => app.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public ShowRule RuleFor(string appId)
    {
        lock (_gate) return _ruled.TryGetValue(appId, out var entry) ? entry.Rule : ShowRule.Show;
    }

    public void SetHidden(string appId, string name, bool isHidden) => Change(appId, () =>
    {
        if (!isHidden) return _hidden.Remove(appId);
        return _hidden.Count < MaxApps && _hidden.TryAdd(appId, new(appId, DeviceNotice.NameOf(name)));
    });

    public void SetRule(string appId, string name, ShowRule rule)
    {
        if (!Enum.IsDefined(rule)) return;
        Change(appId, () =>
        {
            if (rule == ShowRule.Show) return _ruled.Remove(appId);
            if (_ruled.Count >= MaxApps && !_ruled.ContainsKey(appId) || RuleFor(appId) == rule) return false;
            _ruled[appId] = (new(appId, DeviceNotice.NameOf(name)), rule);
            return true;
        });
    }

    public void Reset()
    {
        lock (_gate)
        {
            _hidden.Clear();
            _ruled.Clear();
            Save();
            _isDamaged = false;
        }
        Changed?.Invoke();
    }

    private void Change(string appId, Func<bool> change)
    {
        if (!NoticeText.Fits(appId, DeviceNotice.MaxAppId)) return;
        lock (_gate)
        {
            if (_isDamaged || !change()) return;
        }
        try
        {
            lock (_gate) Save();
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    private void Save() => SafeFile.Write(_path, JsonSerializer.Serialize(new Saved(
        [.. _hidden.Values.Select(app => new SavedApp(app.Id, app.Name, null))],
        [.. _ruled.Values.Select(entry => new SavedApp(entry.App.Id, entry.App.Name, entry.Rule))]), Options));

    private void Load()
    {
        if (!File.Exists(_path)) return;
        if (JsonSerializer.Deserialize<Saved>(File.ReadAllText(_path), Options) is not { Hidden: { } hidden, Ruled: { } ruled }
            || !hidden.Concat(ruled).All(app => app is { Name: { Length: > 0 } } && NoticeText.Fits(app.Id, DeviceNotice.MaxAppId))
            || ruled.Any(app => app.Rule is null)) throw new JsonException();
        foreach (var app in hidden) _hidden[app.Id] = new(app.Id, DeviceNotice.NameOf(app.Name));
        foreach (var app in ruled) _ruled[app.Id] = (new(app.Id, DeviceNotice.NameOf(app.Name)), app.Rule!.Value);
    }

    private void KeepCopy()
    {
        try
        {
            File.Copy(_path, _path + ".bad", overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }
    }

    private sealed record Saved(IReadOnlyList<SavedApp>? Hidden, IReadOnlyList<SavedApp>? Ruled);

    private sealed record SavedApp(string Id, string Name, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ShowRule? Rule);
}
