using System.Globalization;
using System.Text;

namespace LazyControl.Core;

[Flags]
public enum TerminalModifiers { None = 0, Shift = 1, Alt = 2, Control = 4 }

public enum TerminalCommand { Copy, Paste, Leave, ScrollUp, ScrollDown }

public sealed record TerminalPaste(string Text, string Shown, int Lines, bool NeedsQuestion, bool IsTooLong = false)
{
    public override string ToString() => IsTooLong ? "Too long" : NeedsQuestion ? "Question" : "Direct";
}

public static class TerminalKeys
{
    private const int MaxPaste = 65_536;
    private const char Escape = '\u001b';
    private const char Delete = '\u007f';
    private const char Enter = '\r';
    private const char NewLine = '\n';
    private const char Tab = '\t';
    private const int ControlMask = 0x1F;

    public static TerminalCommand? CommandOf(string key, TerminalModifiers modifiers) => (key, modifiers) switch
    {
        ("c" or "C", TerminalModifiers.Control | TerminalModifiers.Shift) or ("Insert", TerminalModifiers.Control) => TerminalCommand.Copy,
        ("v" or "V", TerminalModifiers.Control or (TerminalModifiers.Control | TerminalModifiers.Shift))
            or ("Insert", TerminalModifiers.Shift) => TerminalCommand.Paste,
        ("F6", TerminalModifiers.Control) => TerminalCommand.Leave,
        ("PageUp", TerminalModifiers.Shift) => TerminalCommand.ScrollUp,
        ("PageDown", TerminalModifiers.Shift) => TerminalCommand.ScrollDown,
        _ => null
    };

    public static byte[]? BytesOf(string key, TerminalModifiers modifiers, bool usesApplicationKeys)
    {
        if (CommandOf(key, modifiers) is not null) return null;
        var text = EditingKey(key, modifiers) ?? MovingKey(key, modifiers, usesApplicationKeys) ?? NumberedKey(key, modifiers) ?? LetterKey(key, modifiers);
        return text is null ? null : Encoding.UTF8.GetBytes(text);
    }

    public static string Typed(string text) => string.Concat(Clean(text, keepsTab: false).EnumerateRunes()
        .Select(letter => TerminalLetters.IsNoCharacter(letter) ? Rune.ReplacementChar : letter)).Normalize(NormalizationForm.FormC);

    public static TerminalPaste Paste(string text)
    {
        var sent = Clean(text, keepsTab: true);
        if (Encoding.UTF8.GetByteCount(sent) > MaxPaste) return new("", "", 0, NeedsQuestion: false, IsTooLong: true);
        var lines = sent.Count(letter => letter == Enter) + (sent.Length > 0 && sent[^1] != Enter ? 1 : 0);
        var shown = string.Concat(sent.EnumerateRunes().Select(Shown));
        var hasRemoved = text.EnumerateRunes().Any(letter => Rune.IsControl(letter) && !IsLineEnd(letter));
        return new(sent, shown, lines, hasRemoved || shown != sent);
    }

    private static string? EditingKey(string key, TerminalModifiers modifiers)
    {
        string? bytes = key switch
        {
            "Enter" => $"{Enter}",
            "Tab" => modifiers.HasFlag(TerminalModifiers.Shift) ? $"{Escape}[Z" : $"{Tab}",
            "Escape" => $"{Escape}",
            "Backspace" => modifiers.HasFlag(TerminalModifiers.Control) ? "\b" : $"{Delete}",
            _ => null
        };
        return bytes is not null && modifiers.HasFlag(TerminalModifiers.Alt) ? Escape + bytes : bytes;
    }

    private static string? MovingKey(string key, TerminalModifiers modifiers, bool usesApplicationKeys)
    {
        var (letter, isFunctionKey) = key switch
        {
            "ArrowUp" => ('A', false),
            "ArrowDown" => ('B', false),
            "ArrowRight" => ('C', false),
            "ArrowLeft" => ('D', false),
            "End" => ('F', false),
            "Home" => ('H', false),
            "F1" => ('P', true),
            "F2" => ('Q', true),
            "F3" => ('R', true),
            "F4" => ('S', true),
            _ => default
        };
        if (letter == default) return null;
        if (modifiers != TerminalModifiers.None) return $"{Escape}[1;{NumberOf(modifiers)}{letter}";
        return isFunctionKey || usesApplicationKeys ? $"{Escape}O{letter}" : $"{Escape}[{letter}";
    }

    private static string? NumberedKey(string key, TerminalModifiers modifiers)
    {
        int? number = key switch
        {
            "Insert" => 2,
            "Delete" => 3,
            "PageUp" => 5,
            "PageDown" => 6,
            "F5" => 15,
            "F6" => 17,
            "F7" => 18,
            "F8" => 19,
            "F9" => 20,
            "F10" => 21,
            "F11" => 23,
            "F12" => 24,
            _ => null
        };
        if (number is null) return null;
        return modifiers == TerminalModifiers.None ? $"{Escape}[{number}~" : $"{Escape}[{number};{NumberOf(modifiers)}~";
    }

    private static string? LetterKey(string key, TerminalModifiers modifiers)
    {
        if (!Rune.TryGetRuneAt(key.Length == 0 ? "\0" : key, 0, out var letter) || letter.Utf16SequenceLength != key.Length || Rune.IsControl(letter))
            return null;
        return (modifiers & ~TerminalModifiers.Shift) switch
        {
            TerminalModifiers.Control when key[0] is >= '@' and <= '~' or ' ' => $"{(char)(key[0] & ControlMask)}",
            TerminalModifiers.Alt => Escape + key,
            _ => null
        };
    }

    private static int NumberOf(TerminalModifiers modifiers) => 1 + (int)modifiers;

    private static string Clean(string text, bool keepsTab)
    {
        var clean = new StringBuilder(text.Length);
        var afterEnter = false;
        foreach (var letter in text.EnumerateRunes())
        {
            if (IsLineEnd(letter))
            {
                if (letter.Value != NewLine || !afterEnter) clean.Append(Enter);
            }
            else if (!Rune.IsControl(letter) || keepsTab && letter.Value == Tab) clean.Append(letter);
            afterEnter = letter.Value == Enter;
        }
        return clean.ToString();
    }

    private static bool IsLineEnd(Rune letter) => letter.Value is Enter or NewLine;

    private static string Shown(Rune letter)
    {
        if (letter.Value == Enter) return $"{NewLine}";
        var isBlank = Rune.GetUnicodeCategory(letter) == UnicodeCategory.SpaceSeparator && letter.Value != ' ';
        return isBlank || TerminalLetters.IsInvisible(letter) ? $"[U+{letter.Value:X4}]" : letter.ToString();
    }
}
