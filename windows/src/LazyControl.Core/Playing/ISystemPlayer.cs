namespace LazyControl.Core;

public sealed record SystemPlayer(string AppId, string App, bool IsPlaying, string? Title, string? Artist, TimeSpan? Position, TimeSpan? Length,
    double Speed, IReadOnlyList<PlayerAction> Can, long ReadAt, byte[]? Cover = null)
{
    public override string ToString() => nameof(SystemPlayer);
}

public interface ISystemPlayers : IDisposable
{
    SystemPlayer? Current { get; }
    event Action? Changed;
    void SetOn(bool on);
    void Act(string appId, PlayerAction action, TimeSpan? position);
}
