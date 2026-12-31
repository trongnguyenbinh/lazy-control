namespace LazyControl.Core;

public sealed class NoticeSender : IDisposable
{
    private const int MaxAtViewer = 50;
    private const int MaxPerSecond = 10;
    private const int MaxActionsPerSecond = 10;
    private const int All = 0;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly EchoGuard _echoes;
    private readonly RateLimit _rate;
    private readonly RateLimit _actions;
    private readonly MessagePump _pump;
    private readonly ITimer _timer;
    private readonly SortedDictionary<int, (DeviceNotice Notice, long At)> _sent = [];
    private readonly HashSet<int> _known = [];
    private readonly HashSet<string> _named = [];
    private readonly Dictionary<int, DeviceNotice> _leftOut = [];
    private IReadOnlyList<DeviceNotice>? _present;
    private SendMessage? _send;
    private bool _isWanted;
    private bool _mustClear;

    public NoticeSender(TimeProvider clock)
    {
        _clock = clock;
        _echoes = new(clock);
        _rate = new(MaxPerSecond, Second, clock);
        _actions = new(MaxActionsPerSecond, Second, clock);
        _pump = new(_gate, Next, () => _send);
        _timer = clock.CreateTimer(_ => _pump.Run(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Begin(SendMessage send)
    {
        lock (_gate)
        {
            Forget();
            _send = send;
        }
    }

    public void End()
    {
        lock (_gate)
        {
            Forget();
            _send = null;
        }
    }

    public void SetWanted(bool isWanted)
    {
        lock (_gate)
        {
            _isWanted = isWanted;
            Restart(mustClear: isWanted);
        }
        _pump.Run();
    }

    public void Update(IReadOnlyList<DeviceNotice>? present)
    {
        lock (_gate)
        {
            var hasChangedAccess = present is null != _present is null;
            _present = present is null ? null : [.. present.Where(notice => !IsEcho(notice))];
            var ids = present?.Select(notice => notice.Id).ToHashSet() ?? [];
            if (present is not null) _known.IntersectWith(ids);
            foreach (var gone in _leftOut.Keys.Where(id => !ids.Contains(id)).ToList()) _leftOut.Remove(gone);
            if (hasChangedAccess) Restart(mustClear: _isWanted);
        }
        _pump.Run();
    }

    public void RememberFromViewer(DeviceNotice notice)
    {
        lock (_gate) _echoes.Remember(notice.Title, notice.Text);
    }

    public NoticeResult? Refuses(NoticeAct act, bool mayReply)
    {
        lock (_gate)
        {
            if (!_actions.TryCount()) return NoticeResult.NotPossible;
            if (_present is null || act.Action == NoticeAction.Reply && !mayReply) return NoticeResult.NotAllowed;
            if (act.Action == NoticeAction.Unknown || !_sent.TryGetValue(act.Id, out var sent)) return NoticeResult.NotPossible;
            return act.Action == NoticeAction.Reply && !sent.Notice.Reply ? NoticeResult.NotPossible : null;
        }
    }

    public bool HasNamed(string picture)
    {
        lock (_gate) return _present is not null && _named.Contains(picture);
    }

    public void Dispose()
    {
        End();
        _timer.Dispose();
    }

    private void Forget()
    {
        _isWanted = false;
        _mustClear = false;
        _sent.Clear();
        _named.Clear();
    }

    private void Restart(bool mustClear)
    {
        _sent.Clear();
        _mustClear = mustClear;
        foreach (var notice in _present ?? []) _known.Add(notice.Id);
    }

    private bool IsEcho(DeviceNotice notice)
    {
        if (_leftOut.TryGetValue(notice.Id, out var before) && IsSame(before, notice)) return true;
        _leftOut.Remove(notice.Id);
        if (_sent.TryGetValue(notice.Id, out var sent) && IsSame(sent.Notice, notice) || !_echoes.Has(notice.Title, notice.Text)) return false;
        _leftOut[notice.Id] = notice;
        return true;
    }

    private (PcMessageType, byte[])? Next()
    {
        if (!_isWanted) return null;
        IReadOnlyList<DeviceNotice> target = _present is null ? [] : [.. _present.TakeLast(MaxAtViewer)];
        var gone = _sent.Keys.Except(target.Select(notice => notice.Id)).Cast<int?>().FirstOrDefault();
        var changed = target.Where(notice => !_sent.TryGetValue(notice.Id, out var sent) || !IsSame(sent.Notice, notice)).ToList();
        if (!_mustClear && gone is null && changed.Count == 0) return null;
        if (_rate.Wait is var wait && wait > TimeSpan.Zero) return Later(wait);
        if (_mustClear)
        {
            _mustClear = false;
            return Send(PcMessageType.NoticeGone, PcMessage.Number(All));
        }
        if (gone is { } id)
        {
            _sent.Remove(id);
            return Send(PcMessageType.NoticeGone, PcMessage.Number(id));
        }
        var next = changed.MinBy(WaitFor)!;
        if (WaitFor(next) is var idle && idle > TimeSpan.Zero) return Later(idle);
        var isKnown = !_known.Add(next.Id);
        _sent[next.Id] = (next, _clock.GetTimestamp());
        if (next.Icon is { } icon) _named.Add(icon);
        return Send(PcMessageType.Notice, PcJson.Write(next with { Quiet = next.Quiet || isKnown }));
    }

    private (PcMessageType, byte[])? Later(TimeSpan wait)
    {
        _timer.Change(wait, Timeout.InfiniteTimeSpan);
        return null;
    }

    private (PcMessageType, byte[])? Send(PcMessageType type, byte[] content)
    {
        _rate.TryCount();
        return (type, content);
    }

    private TimeSpan WaitFor(DeviceNotice notice) =>
        _sent.TryGetValue(notice.Id, out var sent) && Second - _clock.GetElapsedTime(sent.At) is var wait && wait > TimeSpan.Zero ? wait : TimeSpan.Zero;

    private static bool IsSame(DeviceNotice one, DeviceNotice other) => one with { Quiet = false } == (other with { Quiet = false });
}
