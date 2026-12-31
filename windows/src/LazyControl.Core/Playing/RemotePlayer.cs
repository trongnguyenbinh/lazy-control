namespace LazyControl.Core;

public sealed class RemotePlayer(TimeProvider clock)
{
    private long _arrivedAt;
    private int? _position;

    public Playing State { get; private set; } = Playing.Nothing;
    public bool IsCurrent { get; private set; }

    public int? Position => IsCurrent ? Counted() : _position;

    public void Take(Playing state)
    {
        State = state;
        IsCurrent = true;
        _position = state.Position;
        _arrivedAt = clock.GetTimestamp();
    }

    public void End()
    {
        _position = Position;
        IsCurrent = false;
    }

    public PlayingAct? Act(PlayerAction action, int? track, int? position)
    {
        if (!IsCurrent || !State.Can.Contains(action)) return null;
        if (action != PlayerAction.Seek) return new(action);
        return track == State.Track && position is >= 0 ? new(action, track, State.Length is { } length ? Math.Min(position.Value, length) : position) : null;
    }

    private int? Counted() => State.PositionAfter(clock.GetElapsedTime(_arrivedAt));
}
