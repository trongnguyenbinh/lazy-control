namespace LazyControl.Core;

public sealed record PlayerNow(Playing State, long ReadAt);

public sealed class PlayerSender : IDisposable
{
    private const int MaxPerSecond = 5;
    private const int MaxActionsPerSecond = 10;
    private const int MaxDrift = 2000;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly RateLimit _rate;
    private readonly RateLimit _actions;
    private readonly MessagePump _pump;
    private readonly ITimer _timer;
    private readonly HashSet<string> _named = [];
    private PlayerNow? _now;
    private bool _isAllowed;
    private bool _isWanted;
    private SendMessage? _send;
    private Playing? _sent;
    private long _sentAt;

    public PlayerSender(TimeProvider clock)
    {
        _clock = clock;
        _rate = new(MaxPerSecond, Second, clock);
        _actions = new(MaxActionsPerSecond, Second, clock);
        _pump = new(_gate, Next, () => _send);
        _timer = clock.CreateTimer(_ => _pump.Run(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Begin(SendMessage send) => Reset(send);

    public void End() => Reset(null);

    public void SetWanted(bool isWanted)
    {
        lock (_gate)
        {
            _isWanted = isWanted;
            _sent = null;
        }
        _pump.Run();
    }

    public void Update(bool isAllowed, PlayerNow? now)
    {
        lock (_gate) (_isAllowed, _now) = (isAllowed, now);
        _pump.Run();
    }

    public PlayingAct? Check(PlayingAct act)
    {
        lock (_gate)
        {
            if (!_actions.TryCount() || !_isAllowed || _now?.State is not { } state || act.Action is not { } action || !state.Can.Contains(action)) return null;
            if (action != PlayerAction.Seek) return act;
            if (act.Track != state.Track) return null;
            return state.Length is { } length && act.Position > length ? act with { Position = length } : act;
        }
    }

    public bool HasNamed(string picture)
    {
        lock (_gate) return _isAllowed && _named.Contains(picture);
    }

    public void Dispose()
    {
        End();
        _timer.Dispose();
    }

    private void Reset(SendMessage? send)
    {
        lock (_gate)
        {
            _send = send;
            _isWanted = false;
            _sent = null;
            _named.Clear();
        }
    }

    private (PcMessageType, byte[])? Next()
    {
        if (!_isWanted) return null;
        var state = !_isAllowed ? Playing.Off : _now is { } now ? now.State.At(_clock.GetElapsedTime(now.ReadAt)) : Playing.Nothing;
        if (_sent is { } sent && !state.DiffersFrom(sent.At(_clock.GetElapsedTime(_sentAt)), MaxDrift)) return null;
        if (_rate.Wait is var wait && wait > TimeSpan.Zero)
        {
            _timer.Change(wait, Timeout.InfiniteTimeSpan);
            return null;
        }
        _rate.TryCount();
        _sent = state;
        _sentAt = _clock.GetTimestamp();
        if (state.Cover is { } cover) _named.Add(cover);
        return (PcMessageType.Playing, state.ToBytes());
    }
}
