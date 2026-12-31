using System.Buffers;

namespace LazyControl.Core;

public static class FileNames
{
    private const int MaxPath = 1024;
    private const int MaxPart = 255;
    private const char Separator = '/';
    private static readonly SearchValues<char> Forbidden = SearchValues.Create("\\:*?\"<>|");
    private static readonly HashSet<string> Reserved = new(
        new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" }.Concat("0123456789\u00B9\u00B2\u00B3".SelectMany(digit => new[] { $"COM{digit}", $"LPT{digit}" })),
        StringComparer.OrdinalIgnoreCase);

    public static bool IsAllowed(string path) => path.Length <= MaxPath && path.Split(Separator).All(IsAllowedPart);

    public static string? ParentOf(string path) => path.LastIndexOf(Separator) is > 0 and var at ? path[..at] : null;

    public static string Under(string folder, string path)
    {
        if (!IsAllowed(path)) throw new InvalidDataException("The path is not allowed.");
        return Path.Combine(Path.GetFullPath(folder), path.Replace(Separator, Path.DirectorySeparatorChar));
    }

    public static IEnumerable<string> Free(string folder, string name, bool isFolder)
    {
        yield return Path.Combine(folder, name);
        var extension = isFolder ? "" : Path.GetExtension(name);
        var stem = name[..^extension.Length];
        for (var number = 2; ; number++)
        {
            var ending = $" ({number}){extension}";
            yield return Path.Combine(folder, stem[..Math.Min(stem.Length, Math.Max(1, MaxPart - ending.Length))] + ending);
        }
    }

    private static bool IsAllowedPart(string part) =>
        part.Length is > 0 and <= MaxPart && part[^1] is not ('.' or ' ')
        && !part.AsSpan().ContainsAny(Forbidden) && !part.Any(char.IsControl)
        && !Reserved.Contains(part.Split('.')[0].TrimEnd(' '));
}
