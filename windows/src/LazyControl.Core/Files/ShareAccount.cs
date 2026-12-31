using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace LazyControl.Core;

public sealed partial record ShareAccount(string Name, string Password)
{
    public const string Prefix = "LazyControl-";
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";
    private const int GroupCount = 4;
    private const int GroupLength = 6;
    private const int NameBytes = 4;

    public static bool IsName(string? name) => name is not null && NamePattern().IsMatch(name);

    public static string NewName() => Prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(NameBytes));

    public static string NewPassword()
    {
        while (true)
        {
            var letters = RandomNumberGenerator.GetString(Upper + Lower + Digits, GroupCount * GroupLength);
            if (letters.Any(char.IsAsciiLetterUpper) && letters.Any(char.IsAsciiLetterLower) && letters.Any(char.IsAsciiDigit))
                return string.Join('-', letters.Chunk(GroupLength).Select(group => new string(group)));
        }
    }

    public override string ToString() => Name;

    [GeneratedRegex(@"\ALazyControl-[0-9a-f]{8}\z")]
    private static partial Regex NamePattern();
}
