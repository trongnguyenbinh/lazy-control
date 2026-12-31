using System.Security.Cryptography;

namespace LazyControl.Core;

public sealed class FileOffer
{
    private const string MarkStream = ":Zone.Identifier";
    private const string MarkKey = "ZoneId=";
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };
    private readonly Lazy<Task<Listing>> _listing;

    public FileOffer(string receiver, FileOfferKind kind, IReadOnlyList<string> paths)
    {
        Receiver = receiver;
        Kind = kind;
        Paths = paths;
        _listing = new(() => Task.Run(() => List(paths)));
    }

    public string Id { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(FileOfferId.Size));
    public string Receiver { get; }
    public FileOfferKind Kind { get; }
    public IReadOnlyList<string> Paths { get; }
    public string Name => Path.GetFileName(Path.TrimEndingDirectorySeparator(Paths[0]));

    public Task<Listing> ListAsync() => _listing.Value;

    public FileOfferMessage ToMessage(bool again) => new(Id, Kind, Paths.Count, Name, again);

    public static long ModifiedOf(FileSystemInfo entry) => Math.Max(0, new DateTimeOffset(entry.LastWriteTimeUtc).ToUnixTimeMilliseconds());

    private static Listing List(IReadOnlyList<string> paths)
    {
        var list = new FileList();
        var files = new List<string>();
        var leftOut = 0;
        foreach (var path in paths)
        {
            if (!Path.IsPathFullyQualified(path) || path.Contains('\0'))
            {
                leftOut++;
                continue;
            }
            FileSystemInfo entry = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            Add(entry, entry.Name);
        }
        return new(list, files, leftOut);

        void Add(FileSystemInfo entry, string path)
        {
            try
            {
                if (!entry.Exists || entry.LinkTarget is not null || !list.TryAdd(Describe(entry, path)))
                {
                    leftOut++;
                    return;
                }
                files.Add(entry.FullName);
                if (entry is not DirectoryInfo folder) return;
                foreach (var child in folder.EnumerateFileSystemInfos("*", Everything)) Add(child, $"{path}/{child.Name}");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                leftOut++;
            }
        }
    }

    private static FileItem Describe(FileSystemInfo entry, string path) => entry is FileInfo file
        ? new(path, file.Length, ModifiedOf(file), ZoneOf(file.FullName))
        : new(path, null, ModifiedOf(entry), null);

    private static int? ZoneOf(string path)
    {
        try
        {
            var mark = File.ReadLines(path + MarkStream).FirstOrDefault(line => line.StartsWith(MarkKey, StringComparison.OrdinalIgnoreCase));
            return mark is not null && int.TryParse(mark.AsSpan(MarkKey.Length), out var zone)
                && zone is FileItem.InternetZone or FileItem.RestrictedZone ? zone : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    public sealed record Listing(FileList List, IReadOnlyList<string> Files, int LeftOut);
}
