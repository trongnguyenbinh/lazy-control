namespace LazyControl.Core;

public sealed record DeviceNotice(int Id, string App, string AppId, string? Title, string? Text, long Time, bool Quiet, bool Reply, string? Icon)
{
    public const int MaxSize = 10_240;
    public const int MaxApp = 64;
    public const int MaxAppId = 255;
    public const int MaxTitle = 200;
    public const int MaxText = 1000;
    public const string NoName = "?";
    public const long MaxTime = 253_402_300_799_999;

    public static DeviceNotice Read(ReadOnlySpan<byte> content)
    {
        var fields = PcJson.Read<Fields>(content);
        if (fields is not { Id: >= 1, Time: >= 0 and <= MaxTime, Quiet: { } isQuiet, Reply: { } takesReply }
            || !NoticeText.Fits(fields.App, MaxApp) || !NoticeText.Fits(fields.AppId, MaxAppId)
            || !NoticeText.FitsOrIsMissing(fields.Title, MaxTitle) || !NoticeText.FitsOrIsMissing(fields.Text, MaxText)
            || fields.Icon is { } icon && !SmallPicture.IsName(icon))
            throw new InvalidDataException("The notification is not valid.");
        return new(fields.Id.Value, NameOf(fields.App), fields.AppId!, NoticeText.Clean(fields.Title, keepsLines: false),
            NoticeText.Clean(fields.Text, keepsLines: true), fields.Time.Value, isQuiet, takesReply, fields.Icon);
    }

    public static string NameOf(string? app) => NoticeText.Prepare(app, MaxApp) ?? NoName;

    public override string ToString() => $"Notice {Id}";

    private sealed record Fields(int? Id, string? App, string? AppId, string? Title, string? Text, long? Time, bool? Quiet, bool? Reply, string? Icon)
    {
        public override string ToString() => nameof(Fields);
    }
}
