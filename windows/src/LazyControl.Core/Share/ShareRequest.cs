using System.Text;

namespace LazyControl.Core;

public sealed record ShareRequest(string Method, string Target, string Host, string? Range, string? IfRange)
{
    private const string LineEnd = "\r\n";
    private const string HostName = "host";
    private const string RangeName = "range";
    private const string IfRangeName = "if-range";
    private const char HighestAscii = '~';

    public static ShareRequest? Parse(ReadOnlySpan<byte> head)
    {
        var lines = Encoding.Latin1.GetString(head).Split(LineEnd);
        if (lines.Any(line => line.Any(letter => char.IsControl(letter) && letter != '\t'))) return null;
        if (lines[0].Split(' ') is not [{ Length: > 0 } method, ['/', ..] target, "HTTP/1.1" or "HTTP/1.0"] || target.Any(letter => letter > HighestAscii)) return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0 || line.AsSpan(0, colon).ContainsAny(' ', '\t')) return null;
            var name = line[..colon];
            var isNew = headers.TryAdd(name, line[(colon + 1)..].Trim(' ', '\t'));
            if (!isNew && name.ToLowerInvariant() is HostName or RangeName or IfRangeName) return null;
        }
        return headers.TryGetValue(HostName, out var host)
            ? new(method, target, host, headers.GetValueOrDefault(RangeName), headers.GetValueOrDefault(IfRangeName))
            : null;
    }

    public override string ToString() => nameof(ShareRequest);
}
