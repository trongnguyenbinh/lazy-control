using System.Security.Cryptography;

namespace LazyControl.Core;

public static class SmallPicture
{
    public const int NameSize = 16;
    public const int MaxSize = 65_536;
    public const int MaxSide = 128;

    public static bool IsName(string text) => text.Length == 2 * NameSize && text.All(char.IsAsciiHexDigitLower);

    public static string? NameOf(byte[] png) => IsSmall(png) && png.Length <= MaxSize - NameSize ? HashOf(png) : null;

    public static byte[] BytesOf(string name) => Convert.FromHexString(name);

    public static string NameFrom(ReadOnlySpan<byte> name) => Convert.ToHexStringLower(name);

    public static byte[] Pack(string name, byte[] png) => [.. BytesOf(name), .. png];

    public static (string Name, byte[] Png) Read(ReadOnlySpan<byte> content)
    {
        var name = NameFrom(content[..NameSize]);
        var png = content[NameSize..].ToArray();
        return IsSmall(png) && HashOf(png) == name ? (name, png) : throw new InvalidDataException("The picture is not valid.");
    }

    private static bool IsSmall(byte[] png) => PngHeader.SizeOf(png) is (>= 1 and <= MaxSide, >= 1 and <= MaxSide);

    private static string HashOf(byte[] png) => NameFrom(SHA256.HashData(png).AsSpan(0, NameSize));
}
