using System.Globalization;
using System.Text;

namespace LazyControl.Core;

public static class TextTyper
{
    public const int MaxCharacters = 5000;
    private const char FirstBeyondVietnamese = '\u2000';

    public static IReadOnlyList<byte[]> ReportsFor(string text, out int skipped)
    {
        var reports = new List<byte[]>();
        foreach (var c in ToTelex(text, out skipped))
        {
            KeyMap.TryMapChar(c, out var usage, out var modifiers);
            if (c == '\n') modifiers = Modifiers.LeftShift;
            reports.Add(Hid.Keyboard(modifiers, usage));
            reports.Add(Hid.Keyboard(Modifiers.None));
        }
        return reports;
    }

    public static string ToTelex(string text, out int skipped)
    {
        skipped = 0;
        var output = new StringBuilder();
        for (var index = 0; index < text.Length;)
        {
            var length = StringInfo.GetNextTextElementLength(text, index);
            if (index + length > MaxCharacters) break;
            var keys = KeysFor(text.Substring(index, length));
            if (keys is null) skipped++;
            output.Append(keys);
            index += length;
        }
        return output.ToString();
    }

    private static string? KeysFor(string character) => character switch
    {
        "\r" or "\r\n" => "\n",
        "\u2018" or "\u2019" => "'",
        "\u201C" or "\u201D" => "\"",
        "\u2013" or "\u2014" => "-",
        "\u2026" => "...",
        "\u00A0" => " ",
        "\u0111" => "dd",
        "\u0110" => "DD",
        [var c] when KeyMap.TryMapChar(c, out _, out _) => character,
        _ => VowelKeys(character)
    };

    private static string? VowelKeys(string character)
    {
        if (character.Any(c => c >= FirstBeyondVietnamese)) return null;
        var parts = character.Normalize(NormalizationForm.FormD);
        var vowel = parts[0];
        if (!"aeiouyAEIOUY".Contains(vowel)) return null;
        var shape = string.Empty;
        var tone = string.Empty;
        foreach (var mark in parts.AsSpan(1))
        {
            var shapeKey = (mark, char.ToLowerInvariant(vowel)) switch
            {
                ('\u0302', 'a' or 'e' or 'o') => vowel.ToString(),
                ('\u0306', 'a') or ('\u031B', 'o' or 'u') => "w",
                _ => string.Empty
            };
            var toneKey = mark switch
            {
                '\u0301' => "s",
                '\u0300' => "f",
                '\u0309' => "r",
                '\u0303' => "x",
                '\u0323' => "j",
                _ => string.Empty
            };
            if (shapeKey.Length > 0 && shape.Length == 0) shape = shapeKey;
            else if (toneKey.Length > 0 && tone.Length == 0) tone = toneKey;
            else return null;
        }
        return vowel + shape + tone;
    }
}
