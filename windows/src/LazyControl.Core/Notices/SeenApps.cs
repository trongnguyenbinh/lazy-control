namespace LazyControl.Core;

public sealed class SeenApps
{
    private const int MaxApps = 200;
    private readonly object _gate = new();
    private readonly Dictionary<string, NoticeApp> _apps = [];
    private bool _hasNew;

    public event Action? Changed;

    public void Add(string id, string name)
    {
        var app = new NoticeApp(id, name);
        lock (_gate)
        {
            if (_apps.TryGetValue(id, out var known) ? known == app : _apps.Count >= MaxApps) return;
            _apps[id] = app;
            _hasNew = true;
        }
    }

    public void TellNew()
    {
        lock (_gate)
        {
            if (!_hasNew) return;
            _hasNew = false;
        }
        Changed?.Invoke();
    }

    public IReadOnlyList<NoticeApp> With(IReadOnlyList<NoticeApp> stored)
    {
        lock (_gate) return [.. _apps.Values.Concat(stored).DistinctBy(app => app.Id).OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
