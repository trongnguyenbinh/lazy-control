namespace LazyControl.Core;

public enum ContentAction { Get }

public enum ContentResult { Accepted, Refused, Failed }

public enum ContentProblem { NotAllowed, Locked, Gone, WrongKind, Place, TooMany, Unavailable, Error }

public sealed record ContentAct(int Request, ContentAction? Action, IReadOnlyList<uint> Entries)
{
    public const int MaxSize = 16_384;
    private const int MaxEntries = 1000;
    private const int MaxAction = 32;

    public static ContentAct Read(byte[] content)
    {
        var fields = JsonFields.Of(content);
        var request = fields.Request();
        if (JsonFields.ValueOf<ContentAction>(fields.Text("action", MaxAction)) is not { } action) return new(request, null, []);
        var entries = fields.List("entries");
        if (entries.Count is 0 or > MaxEntries) throw JsonFields.Invalid();
        return new(request, action, entries.Select(entry => (uint)JsonFields.NumberOf(entry, 1, uint.MaxValue)).Distinct().ToList());
    }

    public byte[] ToBytes() => PcJson.Write(new Fields(Request, JsonFields.NameOf(Action!.Value), Entries));

    public override string ToString() => $"{Request}";

    private sealed record Fields(int Request, string Action, IReadOnlyList<uint> Entries);
}

public sealed record ContentDone(int Request, ContentResult Result, ContentProblem? Problem = null, string? Offer = null, int Left = 0, int Missing = 0)
{
    public const int MaxSize = 256;
    private const int MaxFiles = 100_000;

    public static ContentDone Read(byte[] content)
    {
        var fields = JsonFields.Of(content);
        var request = fields.Request();
        var result = JsonFields.ValueOf<ContentResult>(fields.Text("result"));
        var left = (int)(fields.NumberIfThere("left", 0, MaxFiles) ?? 0);
        var missing = (int)(fields.NumberIfThere("missing", 0, MaxFiles) ?? 0);
        if (result == ContentResult.Accepted && fields.TokenIfThere("offer") is { } offer) return new(request, ContentResult.Accepted, null, offer, left, missing);
        var problem = result is ContentResult.Refused or ContentResult.Failed ? JsonFields.ValueOf<ContentProblem>(fields.TextIfThere("reason")) : null;
        return new(request, result == ContentResult.Refused ? ContentResult.Refused : ContentResult.Failed, problem ?? ContentProblem.Error, null, left, missing);
    }

    public override string ToString() => $"{Request}, {Result}";
}
