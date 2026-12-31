using Microsoft.Win32.SafeHandles;

namespace LazyControl.Core;

public sealed record SharedFile(string Path, string Name, long Size, DateTime Modified)
{
    public static SharedFile? From(string path)
    {
        try
        {
            if (!System.IO.Path.IsPathFullyQualified(path)) return null;
            using var file = OpenHandle(path);
            return new(path, System.IO.Path.GetFileName(path), RandomAccess.GetLength(file), File.GetLastWriteTimeUtc(file));
        }
        catch (Exception error) when (IsUnreadable(error))
        {
            return null;
        }
    }

    public SafeFileHandle? Open()
    {
        SafeFileHandle? file = null;
        var isUnchanged = false;
        try
        {
            file = OpenHandle(Path);
            isUnchanged = IsUnchanged(file);
            return isUnchanged ? file : null;
        }
        catch (Exception error) when (IsUnreadable(error))
        {
            return null;
        }
        finally
        {
            if (!isUnchanged) file?.Dispose();
        }
    }

    public bool IsUnchanged(SafeFileHandle file) => RandomAccess.GetLength(file) == Size && File.GetLastWriteTimeUtc(file) == Modified;

    public override string ToString() => nameof(SharedFile);

    private static SafeFileHandle OpenHandle(string path) =>
        File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.Asynchronous);

    private static bool IsUnreadable(Exception error) =>
        error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;
}

public sealed record ShareContent(IReadOnlyList<SharedFile> Files, string? Text, int LeftOut)
{
    public static ShareContent OfText(string text) => new([], text, 0);

    public static ShareContent OfFiles(IReadOnlyList<string> paths)
    {
        var files = paths.Select(SharedFile.From).OfType<SharedFile>().ToList();
        return new(files, null, paths.Count - files.Count);
    }

    public override string ToString() => nameof(ShareContent);
}
