using System.Buffers.Binary;

namespace LazyControl.Core;

public enum NoticeAction { Unknown, Dismiss, Reply }

public sealed record NoticeAct(int Request, int Id, NoticeAction Action, string? Text)
{
    public const int MaxSize = 8192;
    private const string DismissName = "dismiss";
    private const string ReplyName = "reply";
    private const int MaxText = 1000;

    public static NoticeAct Read(ReadOnlySpan<byte> content)
    {
        if (PcJson.Read<Head>(content) is not { Request: >= 1, Id: >= 1, Action: { } name } head) throw Invalid();
        var action = name switch
        {
            DismissName => NoticeAction.Dismiss,
            ReplyName => NoticeAction.Reply,
            _ => NoticeAction.Unknown
        };
        var text = action == NoticeAction.Reply ? PcJson.Read<Body>(content).Text : null;
        if (action == NoticeAction.Reply && (!NoticeText.Fits(text, MaxText) || NoticeText.Clean(text, keepsLines: true) != text)) throw Invalid();
        return new(head.Request.Value, head.Id.Value, action, text);
    }

    public static string? PrepareReply(string typed) =>
        NoticeText.Prepare(typed.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' '), MaxText, keepsLines: true);

    public byte[] ToBytes() => PcJson.Write(new Fields(Request, Id, Action == NoticeAction.Reply ? ReplyName : DismissName, Text));

    public override string ToString() => $"{Action} {Request}";

    private static InvalidDataException Invalid() => new("The action for a notification is not valid.");

    private sealed record Head(int? Request, int? Id, string? Action);

    private sealed record Body(string? Text)
    {
        public override string ToString() => nameof(Body);
    }

    private sealed record Fields(int Request, int Id, string Action, string? Text)
    {
        public override string ToString() => nameof(Fields);
    }
}

public enum NoticeResult : byte { Done = 1, NotAllowed = 2, NotPossible = 3 }

public sealed record NoticeDone(int Request, NoticeResult Result)
{
    public const int Size = sizeof(int) + 1;

    public static NoticeDone Read(ReadOnlySpan<byte> content)
    {
        var done = new NoticeDone(BinaryPrimitives.ReadInt32LittleEndian(content), (NoticeResult)content[^1]);
        return done.Request >= 1 && Enum.IsDefined(done.Result) ? done : throw new InvalidDataException("The result for a notification is not valid.");
    }

    public byte[] ToBytes() => [.. PcMessage.Number(Request), (byte)Result];
}
