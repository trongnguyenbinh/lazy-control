using System.Text;

namespace LazyControl.Core;

internal static class NoticeText
{
    private const char LineFeed = '\n';

    public static string? Clean(string? text, bool keepsLines)
    {
        if (text is null) return null;
        var clean = string.Concat(text.Where(letter => !char.IsControl(letter) || keepsLines && letter == LineFeed));
        return clean.Length > 0 ? clean : null;
    }

    public static string? Prepare(string? text, int maxLength, bool keepsLines = false) =>
        Clean(text, keepsLines) is { } clean && !string.IsNullOrWhiteSpace(clean) ? Cut(Whole(clean), maxLength) : null;

    public static string Cut(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..(char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength)];

    public static bool FitsOrIsMissing(string? text, int maxLength) => text is null || Fits(text, maxLength);

    public static bool Fits(string? text, int maxLength) => text is { Length: > 0 } && text.Length <= maxLength;

    private static string Whole(string text) => Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text));
}
