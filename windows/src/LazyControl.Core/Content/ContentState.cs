namespace LazyControl.Core;

public enum AreaState { Off, None, Missing, Locked, Some, Ready }

public sealed record ContentState(AreaState Photos, bool KeepsPlace = false, bool MayGet = false)
{
    public const int MaxSize = 4096;
    private const int MaxActions = 16;
    private const int MaxAction = 32;

    public bool IsOpen => Photos is AreaState.Locked || IsUsable;

    public bool IsUsable => Photos is AreaState.Some or AreaState.Ready;

    public static ContentState Read(byte[] content)
    {
        var fields = JsonFields.Of(content);
        var can = fields.Has("can") ? fields.List("can").Select(JsonFields.TextOf).ToList() : [];
        if (can.Count > MaxActions || can.Any(action => action.Length is 0 or > MaxAction)) throw JsonFields.Invalid();
        return new(JsonFields.ValueOf<AreaState>(fields.TextIfThere("photos")) ?? AreaState.Off, fields.Flag("place"),
            can.Contains(JsonFields.NameOf(ContentAction.Get)));
    }
}
