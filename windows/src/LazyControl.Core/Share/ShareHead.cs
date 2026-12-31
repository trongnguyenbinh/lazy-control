using System.Globalization;
using System.Net;
using System.Text;

namespace LazyControl.Core;

public static class ShareHead
{
    public const string PageType = "text/html; charset=utf-8";
    public const string FileType = "application/octet-stream";
    private const char Replacement = '_';

    public static byte[] For(HttpStatusCode status, string type, long length, params IReadOnlyList<(string Name, string Value)> more)
    {
        var head = new StringBuilder();
        head.Append(CultureInfo.InvariantCulture, $"HTTP/1.1 {(int)status} {status}\r\n");
        Add("Date", DateTimeOffset.UtcNow.ToString("R", CultureInfo.InvariantCulture));
        Add("Content-Type", type);
        Add("Content-Length", length.ToString(CultureInfo.InvariantCulture));
        Add("Cache-Control", "no-store");
        Add("X-Content-Type-Options", "nosniff");
        Add("Referrer-Policy", "no-referrer");
        Add("Content-Security-Policy", SharePages.Policy);
        Add("Cross-Origin-Resource-Policy", "same-origin");
        Add("Connection", "close");
        foreach (var (name, value) in more) Add(name, value);
        return Encoding.ASCII.GetBytes(head.Append("\r\n").ToString());

        void Add(string name, string value) => head.Append(name).Append(": ").Append(value).Append("\r\n");
    }

    public static string Attachment(string name)
    {
        var plain = string.Concat(name.Select(letter => letter is < ' ' or > '~' or '"' or '\\' or '%' ? Replacement : letter));
        return $"attachment; filename=\"{plain}\"; filename*=UTF-8''{Uri.EscapeDataString(name)}";
    }
}
