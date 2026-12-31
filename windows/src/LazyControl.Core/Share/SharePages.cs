using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace LazyControl.Core;

public static class SharePages
{
    private const int UnitStep = 1000;
    private const int FirstPreciseUnit = 3;
    private static readonly string[] Units = ["", "kB", "MB", "GB", "TB"];
    private static readonly string Style = ReadPart("page.css");
    private static readonly string Script = ReadPart("page.js");

    public static string Policy { get; } = $"default-src 'none'; script-src 'sha256-{HashOf(Script)}'; style-src 'sha256-{HashOf(Style)}'; "
        + "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public static byte[] Content(string secret, ShareContent content, Texts texts) => content.Text is { } text
        ? Page(texts, "share.page.text", $"""
            <textarea id="text" readonly dir="auto" rows="12" aria-labelledby="title">
            {Escape(text)}</textarea>
            <button id="copy" type="button">{Escape(texts["share.page.copy"])}</button>
            <p id="done" role="status" data-done="{Escape(texts["share.page.copied"])}" data-failed="{Escape(texts["share.page.copyFailed"])}"></p>
            <p>{Escape(texts["share.page.time"])}</p>
            """, Script)
        : Page(texts, "share.page.files", $"""
            <p>{Escape(texts["share.page.filesHint"])}</p>
            <ul>{string.Concat(content.Files.Select((file, index) => Row(secret, file, index, texts)))}</ul>
            <p>{Escape(texts["share.page.time"])}</p>
            """);

    public static byte[] Unknown(Texts texts) => Note(texts, "share.page.unknown");

    public static byte[] Changed(Texts texts) => Note(texts, "share.page.changed");

    public static string SizeOf(long size, Texts texts)
    {
        var unit = 0;
        var value = (decimal)size;
        while (value >= UnitStep && unit < Units.Length - 1)
        {
            value /= UnitStep;
            unit++;
        }
        var number = value.ToString(unit >= FirstPreciseUnit ? "0.##" : "0", CultureInfo.GetCultureInfo(texts.Language));
        return unit == 0 ? texts.Format("share.page.bytes", number) : $"{number} {Units[unit]}";
    }

    private static string Row(string secret, SharedFile file, int index, Texts texts) =>
        string.Create(CultureInfo.InvariantCulture, $"<li><a href=\"/{secret}/{index}\"><bdi>{Escape(file.Name)}</bdi> <small>{Escape(SizeOf(file.Size, texts))}</small></a></li>");

    private static byte[] Note(Texts texts, string key) => Page(texts, key, "");

    private static byte[] Page(Texts texts, string title, string body, string? script = null) => Encoding.UTF8.GetBytes(
        $"""
        <!DOCTYPE html>
        <html lang="{texts.Language}">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{Escape(texts[title])}</title>
        <style>{Style}</style>
        </head>
        <body>
        <main>
        <h1 id="title">{Escape(texts[title])}</h1>
        {body}
        </main>{(script is null ? "" : $"\n<script>{script}</script>")}
        </body>
        </html>

        """.Replace("\r\n", "\n"));

    private static string Escape(string text) => WebUtility.HtmlEncode(text).Replace("\r", "&#13;");

    private static string ReadPart(string name)
    {
        using var reader = new StreamReader(typeof(SharePages).Assembly.GetManifestResourceStream($"share.{name}")!);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    private static string HashOf(string part) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(part)));
}
