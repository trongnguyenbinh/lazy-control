namespace LazyControl.Core;

public enum PlaceProblem { NotLocal, Refused, Taken }

public sealed record FoundPlace(string? Folder, PlaceProblem? Problem);

public sealed class SharePlace(IReadOnlyList<string> refused)
{
    private const string FileSystem = "NTFS";
    private static readonly string[] CloudFolders = ["OneDrive", "OneDriveConsumer", "OneDriveCommercial"];

    public static SharePlace ForThisPc()
    {
        var folders = new List<string?>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
        };
        folders.AddRange(CloudFolders.Select(Environment.GetEnvironmentVariable));
        return new(folders.Where(folder => !string.IsNullOrEmpty(folder)).Select(folder => folder!).ToList());
    }

    public static bool IsSharedFolder(string? path) =>
        IsOnDrive(path) && Path.GetFullPath(path!) == path && Path.GetFileName(path) == SharedFolder.Name;

    public static bool IsInside(string path, string folder)
    {
        var above = Path.TrimEndingDirectorySeparator(folder);
        return path.StartsWith(above, StringComparison.OrdinalIgnoreCase)
            && (path.Length == above.Length || path[above.Length] == Path.DirectorySeparatorChar);
    }

    public FoundPlace Find(string place)
    {
        try
        {
            if (!IsOnDrive(place) || !Directory.Exists(place)) return new(null, PlaceProblem.NotLocal);
            var full = Path.GetFullPath(place);
            var drive = new DriveInfo(Path.GetPathRoot(full)!);
            if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != FileSystem) return new(null, PlaceProblem.NotLocal);
            if (refused.Any(folder => IsInside(full, folder)) || IsInSharedFolder(full) || GoesThroughLink(full)) return new(null, PlaceProblem.Refused);
            var folder = Path.Combine(full, SharedFolder.Name);
            return Path.Exists(folder) && !FolderAccess.IsOurs(folder) ? new(null, PlaceProblem.Taken) : new(folder, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new(null, PlaceProblem.NotLocal);
        }
    }

    private static bool IsOnDrive(string? path) =>
        path is { Length: > 2 } && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == Path.DirectorySeparatorChar;

    private static bool IsInSharedFolder(string path) =>
        path.Split(Path.DirectorySeparatorChar).Contains(SharedFolder.Name, StringComparer.OrdinalIgnoreCase);

    private static bool GoesThroughLink(string path)
    {
        for (var folder = new DirectoryInfo(path); folder?.Parent is not null; folder = folder.Parent)
            if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
        return false;
    }
}
