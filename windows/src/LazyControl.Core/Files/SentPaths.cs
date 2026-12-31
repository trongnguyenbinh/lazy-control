using System.Text.Json;

namespace LazyControl.Core;

public static class SentPaths
{
    public const int MaxSize = 1_048_576;

    public static byte[] Write(IReadOnlyList<string> paths) => JsonSerializer.SerializeToUtf8Bytes(paths);

    public static IReadOnlyList<string> Read(ReadOnlySpan<byte> content)
    {
        try
        {
            var paths = JsonSerializer.Deserialize<List<string?>>(content);
            return paths is { Count: > 0 and <= FileList.MaxItems } && paths.All(path => path is not null && Path.IsPathFullyQualified(path))
                ? paths.OfType<string>().ToList()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
