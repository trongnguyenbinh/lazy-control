namespace LazyControl.Core;

public enum PlayerState { None, Off, Paused, Playing }

public enum PlayerAction { Play, Pause, Next, Previous, Seek }

public sealed record Playing(PlayerState State, string App = "", int Track = 0, string? Title = null, string? Artist = null, int? Position = null,
    int? Length = null, int Speed = Playing.NormalSpeed, string? Cover = null)
{
    public const int MaxSize = 4096;
    public const int NormalSpeed = 100;
    public const int MaxSpeed = 1000;
    public const int MaxName = 200;
    private const int MaxActions = 16;
    private const int MaxAction = 32;
    private const string PlayingName = "playing";
    private const string PausedName = "paused";
    private const string NoneName = "none";
    private const string OffName = "off";

    public static Playing Nothing { get; } = new(PlayerState.None);
    public static Playing Off { get; } = new(PlayerState.Off);

    public IReadOnlyList<PlayerAction> Can { get; init; } = [];

    public bool HasPlayer => State is PlayerState.Playing or PlayerState.Paused;

    public static Playing Read(ReadOnlySpan<byte> content)
    {
        var state = PcJson.Read<Head>(content).State switch
        {
            null => throw Invalid(),
            PlayingName => PlayerState.Playing,
            PausedName => PlayerState.Paused,
            OffName => PlayerState.Off,
            _ => PlayerState.None
        };
        if (state is PlayerState.None or PlayerState.Off) return state == PlayerState.Off ? Off : Nothing;
        var fields = PcJson.Read<Fields>(content);
        if (fields is not { Track: >= 1, Position: null or >= 0, Length: null or >= 1, Speed: null or >= 1 and <= MaxSpeed, Can: { Count: <= MaxActions } can }
            || !NoticeText.Fits(fields.App, DeviceNotice.MaxApp)
            || !NoticeText.FitsOrIsMissing(fields.Title, MaxName) || !NoticeText.FitsOrIsMissing(fields.Artist, MaxName)
            || can.Any(name => name is not { Length: <= MaxAction })
            || fields.Cover is { } cover && !SmallPicture.IsName(cover)) throw Invalid();
        return new(state, DeviceNotice.NameOf(fields.App), fields.Track.Value, NoticeText.Clean(fields.Title, keepsLines: false),
            NoticeText.Clean(fields.Artist, keepsLines: false), fields.Position, fields.Length, fields.Speed ?? NormalSpeed, fields.Cover)
        {
            Can = can.Select(PlayerActions.Find).OfType<PlayerAction>().Distinct().ToList()
        };
    }

    public int? PositionAfter(TimeSpan elapsed)
    {
        if (State != PlayerState.Playing || Position is not { } start) return Position;
        return (int)Math.Min(start + elapsed.TotalMilliseconds * Speed / NormalSpeed, Length is { } length ? Math.Max(length, start) : int.MaxValue);
    }

    public Playing At(TimeSpan elapsed) => this with { Position = PositionAfter(elapsed) };

    public bool DiffersFrom(Playing other, int maxDrift)
    {
        if (State != other.State || !HasPlayer) return State != other.State;
        if (Position is null != other.Position is null || Position is { } here && other.Position is { } there && Math.Abs((long)here - there) > maxDrift) return true;
        return !(this with { Position = null, Can = [] }).Equals(other with { Position = null, Can = [] }) || !Can.SequenceEqual(other.Can);
    }

    public byte[] ToBytes() => PcJson.Write(HasPlayer
        ? new Fields(State == PlayerState.Playing ? PlayingName : PausedName, App, Track, Title, Artist, Position, Length, Speed, Can.Select(PlayerActions.NameOf).ToList(), Cover)
        : new Fields(State == PlayerState.Off ? OffName : NoneName));

    public override string ToString() => $"{State}";

    private static InvalidDataException Invalid() => new("The state of the player is not valid.");

    private sealed record Head(string? State);

    private sealed record Fields(string State, string? App = null, int? Track = null, string? Title = null, string? Artist = null, int? Position = null,
        int? Length = null, int? Speed = null, IReadOnlyList<string>? Can = null, string? Cover = null)
    {
        public override string ToString() => nameof(Fields);
    }
}

internal static class PlayerActions
{
    public static string NameOf(PlayerAction action) => action.ToString().ToLowerInvariant();

    public static PlayerAction? Find(string name) =>
        Enum.GetValues<PlayerAction>().Where(action => NameOf(action) == name).Select(action => (PlayerAction?)action).FirstOrDefault();
}

public sealed record PlayingAct(PlayerAction? Action, int? Track = null, int? Position = null)
{
    public const int MaxSize = 128;

    public static PlayingAct Read(ReadOnlySpan<byte> content)
    {
        if (PcJson.Read<Head>(content).Action is not { } name) throw Invalid();
        var action = PlayerActions.Find(name);
        if (action != PlayerAction.Seek) return new(action);
        return PcJson.Read<Target>(content) is { Track: >= 1, Position: >= 0 } target ? new(action, target.Track, target.Position) : throw Invalid();
    }

    public byte[] ToBytes() => PcJson.Write(new Fields(PlayerActions.NameOf(Action!.Value), Track, Position));

    private static InvalidDataException Invalid() => new("The action for the player is not valid.");

    private sealed record Head(string? Action);

    private sealed record Target(int? Track, int? Position);

    private sealed record Fields(string Action, int? Track, int? Position);
}
