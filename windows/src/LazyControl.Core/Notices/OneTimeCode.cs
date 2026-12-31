using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LazyControl.Core;

public static partial class OneTimeCode
{
    private const char Dash = '-';
    private const char Space = ' ';
    private const int MinusSign = 0x2212;

    public static bool IsIn(string? title, string? text)
    {
        var all = Plain($"{title}\n{text}");
        return Word().IsMatch(all) && (Digits().IsMatch(all) || Mixed().IsMatch(all) || Capitals().IsMatch(all));
    }

    private static string Plain(string text)
    {
        var valid = string.Concat(text.EnumerateRunes());
        var plain = new StringBuilder();
        foreach (var rune in valid.Normalize(NormalizationForm.FormKC).EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune)) plain.Append(Space);
            else if (rune.Value == MinusSign || Rune.GetUnicodeCategory(rune) == UnicodeCategory.DashPunctuation) plain.Append(Dash);
            else if (!IsInvisible(rune)) plain.Append(rune);
        }
        return plain.ToString();
    }

    private static bool IsInvisible(Rune rune) => Rune.GetUnicodeCategory(rune)
        is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;

    [GeneratedRegex(@"(?<!\d)\d(?:[ .·•_\-]{0,3}\d){3,7}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();

    [GeneratedRegex(@"(?<![a-z\d])(?=[a-z\-]{0,14}\d)[a-z\d](?:-?[a-z\d]){3,7}(?![a-z\d])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Mixed();

    [GeneratedRegex(@"(?<![A-Z\d])(?=[A-Z ]{0,4}\d)[A-Z\d]{3,4} [A-Z\d]{3,4}(?![A-Z\d])", RegexOptions.CultureInvariant)]
    private static partial Regex Capitals();

    [GeneratedRegex(@"(?<!\p{L})(?:(?:codes?|otp|[2m]fa|2sv|tan|pin|token|security|sign[ -]?in|log[ -]?[io]n|"
        + @"m[ãa]|mật khẩu|mat khau|xác (?:thực|minh|nhận)|xac (?:thuc|minh|nhan)|kích hoạt|kich hoat|đăng nhập|dang nhap)(?!\p{L})|"
        + @"(?:verif|authenti|confirm|passw|passc|activat|one[ -]?time|two[ -]?factor))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Word();
}
