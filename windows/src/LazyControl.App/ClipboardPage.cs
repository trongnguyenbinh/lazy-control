using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public sealed record UiKept(string Id, string? Text, bool IsCut, DateTimeOffset Time, string? Source)
{
    private const int MaxText = 300;

    public static UiKept From(ClipboardEntry entry)
    {
        if (entry.Content.Text is not { } text) return new(entry.Id, null, false, entry.Time, entry.Source);
        var shown = text.AsSpan().Trim();
        var length = Math.Min(shown.Length, MaxText);
        if (length < shown.Length && char.IsHighSurrogate(shown[length - 1])) length--;
        return new(entry.Id, shown[..length].ToString(), length < shown.Length, entry.Time, entry.Source);
    }

    public override string ToString() => Id;
}

public sealed record UiClipboard(bool On, bool HasEntries, string? Newest, IReadOnlyList<UiKept> Entries)
{
    public string Type => "clipboard";
}

public sealed class ClipboardPage : IDisposable
{
    private readonly ClipboardHistory _history;
    private readonly Func<bool> _isKept;
    private readonly Action<bool> _keep;
    private readonly Action<string, Action> _copy;
    private readonly Func<byte[], byte[]?> _preview;
    private readonly Action<string> _post;
    private readonly object _gate = new();
    private readonly Dictionary<string, string?> _previews = [];
    private readonly HashSet<string> _onPage = [];
    private string _search = "";
    private string? _sent;
    private bool _isOpen;
    private bool _isStale;
    private bool _isDrawing;

    public ClipboardPage(ClipboardHistory history, Func<bool> isKept, Action<bool> keep, Action<string, Action> copy,
        Func<byte[], byte[]?> preview, Action<string> post)
    {
        _history = history;
        _isKept = isKept;
        _keep = keep;
        _copy = copy;
        _preview = preview;
        _post = post;
        history.Changed += Refresh;
    }

    public void Handle(ClipboardCommand command)
    {
        switch (command.Action)
        {
            case ClipboardAction.Open:
                Open(command.Enabled);
                break;
            case ClipboardAction.Keep:
                Keep(command.Enabled);
                break;
            case ClipboardAction.Search:
                lock (_gate) _search = command.Text;
                Refresh();
                break;
            case ClipboardAction.Copy when _history.Get(command.Text) is not null:
                _copy(command.Text, () => Say("copied"));
                break;
            case ClipboardAction.Remove when _history.Get(command.Text) is not null:
                _history.Remove(command.Text);
                Say("removed");
                break;
            case ClipboardAction.Copy or ClipboardAction.Remove:
                _history.RemoveExpired();
                break;
            case ClipboardAction.Clear when _history.Clear(command.Text):
                Say("cleared");
                break;
        }
    }

    public void Dispose()
    {
        _history.Changed -= Refresh;
        Open(false);
    }

    private void Open(bool isOpen)
    {
        lock (_gate)
        {
            _isOpen = isOpen;
            _isStale = true;
            _search = "";
            _sent = null;
            _previews.Clear();
            _onPage.Clear();
        }
        Refresh();
    }

    private void Keep(bool isKept)
    {
        try
        {
            _keep(isKept);
        }
        finally
        {
            lock (_gate) _sent = null;
            Refresh();
        }
    }

    private void Say(string done) => Post(new { type = "clipboardDone", done });

    private void Refresh()
    {
        lock (_gate)
        {
            _isStale = true;
            if (!_isOpen || _isDrawing) return;
            _isDrawing = true;
        }
        _ = Task.Run(Draw);
    }

    private void Draw()
    {
        var isDone = false;
        try
        {
            while (!isDone) isDone = !DrawNext();
        }
        finally
        {
            if (!isDone)
                lock (_gate) _isDrawing = false;
        }
    }

    private bool DrawNext()
    {
        string search;
        lock (_gate)
        {
            _isDrawing = _isOpen && _isStale;
            if (!_isDrawing) return false;
            _isStale = false;
            search = _search;
        }
        var all = _history.Find("");
        var shown = search.Length == 0 ? all : _history.Find(search);
        var json = JsonSerializer.Serialize(new UiClipboard(_isKept(), all.Count > 0, all.Count > 0 ? all[0].Id : null, shown.Select(UiKept.From).ToList()), UiJson.Options);
        lock (_gate)
        {
            foreach (var gone in _previews.Keys.Except(all.Select(entry => entry.Id)).ToList()) _previews.Remove(gone);
            _onPage.IntersectWith(shown.Select(entry => entry.Id));
            if (_isOpen && json != _sent)
            {
                _post(json);
                _sent = json;
            }
        }
        foreach (var entry in shown.Where(entry => entry.Content.Text is null))
            if (!ShowPreview(entry)) break;
        return true;
    }

    private bool ShowPreview(ClipboardEntry entry)
    {
        string? preview;
        bool isMade;
        lock (_gate)
        {
            if (!_isOpen || _isStale) return false;
            if (_onPage.Contains(entry.Id)) return true;
            isMade = _previews.TryGetValue(entry.Id, out preview);
        }
        if (!isMade) preview = _preview(entry.Content.Bytes) is { } png ? Convert.ToBase64String(png) : null;
        lock (_gate)
        {
            _previews[entry.Id] = preview;
            if (!_isOpen || _isStale) return false;
            _onPage.Add(entry.Id);
        }
        if (preview is not null) Post(new { type = "clipboardPreview", id = entry.Id, picture = preview });
        return true;
    }

    private void Post(object message)
    {
        var json = JsonSerializer.Serialize(message, UiJson.Options);
        lock (_gate)
            if (_isOpen) _post(json);
    }
}
