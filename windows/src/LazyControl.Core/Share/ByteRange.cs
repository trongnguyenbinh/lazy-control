namespace LazyControl.Core;

public sealed record ByteRange(long First, long Length)
{
    private const string Unit = "bytes=";
    private static readonly ByteRange Outside = new(0, 0);

    public bool IsOutside => Length == 0;

    public static ByteRange? Read(string? header, long size)
    {
        if (header is null || !header.StartsWith(Unit, StringComparison.OrdinalIgnoreCase)) return null;
        if (header[Unit.Length..].Split('-') is not [var from, var to] || !IsNumber(from) || !IsNumber(to) || from.Length + to.Length == 0) return null;
        if (from.Length == 0)
        {
            var count = Math.Min(NumberOf(to), size);
            return count == 0 ? Outside : new(size - count, count);
        }
        var first = NumberOf(from);
        var last = to.Length == 0 ? long.MaxValue : NumberOf(to);
        if (last < first) return null;
        return first >= size ? Outside : new(first, Math.Min(last, size - 1) - first + 1);
    }

    private static bool IsNumber(string digits) => digits.All(char.IsAsciiDigit);

    private static long NumberOf(string digits) => long.TryParse(digits, out var number) ? number : long.MaxValue;
}
