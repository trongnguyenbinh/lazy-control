namespace LazyControl.Core;

public enum NoticeState { Shown, Hidden, Replying, Replied, NotAllowed, NotPossible, NotConfirmed }

public sealed record NoticeEntry(DeviceNotice Notice, NoticeState State = NoticeState.Shown);

public sealed record NoticeOutcome(int Id, NoticeAction Action, NoticeState State);

public sealed class NoticeList(TimeProvider clock)
{
    private const int MaxEntries = 50;
    private static readonly TimeSpan ActionLimit = TimeSpan.FromSeconds(5);
    private readonly List<NoticeEntry> _entries = [];
    private readonly Dictionary<int, (int Id, NoticeAction Action, long At)> _open = [];
    private int _lastRequest;

    public bool IsCurrent { get; private set; }

    public TimeSpan? Wait
    {
        get
        {
            if (_open.Count == 0) return null;
            var wait = ActionLimit - clock.GetElapsedTime(_open.Values.Min(open => open.At));
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }
    }

    public IReadOnlyList<NoticeEntry> Entries => [.. _entries.Where(entry => entry.State != NoticeState.Hidden)];

    public void Begin()
    {
        IsCurrent = true;
        _lastRequest = 0;
        _open.Clear();
    }

    public IReadOnlyList<NoticeOutcome> End()
    {
        IsCurrent = false;
        return SettleAll(_open.Keys);
    }

    public void Put(DeviceNotice notice)
    {
        ForgetDismissing(notice.Id);
        if (IndexOf(notice.Id) is var index && index >= 0)
            _entries[index] = new(notice, _entries[index].State == NoticeState.Replying ? NoticeState.Replying : NoticeState.Shown);
        else _entries.Add(new(notice));
        if (_entries.Count > MaxEntries) Remove(_entries[0].Notice.Id);
    }

    public void Remove(int id)
    {
        if (id == 0)
        {
            Clear();
            return;
        }
        ForgetDismissing(id);
        _entries.RemoveAll(entry => entry.Notice.Id == id);
    }

    public void Clear()
    {
        foreach (var entry in _entries) ForgetDismissing(entry.Notice.Id);
        _entries.Clear();
    }

    public NoticeAct? Act(int id, NoticeAction action, string? text = null)
    {
        if (!IsCurrent || IndexOf(id) is not (>= 0 and var index) || _entries[index].State is NoticeState.Hidden or NoticeState.Replying) return null;
        if (action == NoticeAction.Reply && (text is null || !_entries[index].Notice.Reply)) return null;
        _open[++_lastRequest] = (id, action, clock.GetTimestamp());
        _entries[index] = _entries[index] with { State = action == NoticeAction.Reply ? NoticeState.Replying : NoticeState.Hidden };
        return new(_lastRequest, id, action, text);
    }

    public NoticeOutcome? Settle(NoticeDone done)
    {
        if (!_open.TryGetValue(done.Request, out var open)) return null;
        return done.Result switch
        {
            NoticeResult.NotAllowed => Settle(done.Request, NoticeState.NotAllowed),
            NoticeResult.NotPossible => Settle(done.Request, NoticeState.NotPossible),
            _ => open.Action == NoticeAction.Reply ? Settle(done.Request, NoticeState.Replied) : null
        };
    }

    public IReadOnlyList<NoticeOutcome> Expire() =>
        SettleAll(_open.Where(open => clock.GetElapsedTime(open.Value.At) >= ActionLimit).Select(open => open.Key));

    private IReadOnlyList<NoticeOutcome> SettleAll(IEnumerable<int> requests) =>
        [.. requests.ToList().Select(request => Settle(request, NoticeState.NotConfirmed))];

    private NoticeOutcome Settle(int request, NoticeState state)
    {
        _open.Remove(request, out var open);
        if (IndexOf(open.Id) is >= 0 and var index) _entries[index] = _entries[index] with { State = state };
        return new(open.Id, open.Action, state);
    }

    private void ForgetDismissing(int id)
    {
        foreach (var request in _open.Where(open => open.Value.Id == id && open.Value.Action == NoticeAction.Dismiss).Select(open => open.Key).ToList()) _open.Remove(request);
    }

    private int IndexOf(int id) => _entries.FindIndex(entry => entry.Notice.Id == id);
}
