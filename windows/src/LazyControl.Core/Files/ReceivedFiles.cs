using Microsoft.Win32.SafeHandles;

namespace LazyControl.Core;

public sealed class ReceivedFiles
{
    private const string PartialFolder = ".lazy-control-partial";
    private const string MarkStream = ":Zone.Identifier";
    private const int InvalidName = unchecked((int)0x8007007B);
    private const int InvalidParameter = unchecked((int)0x80070057);
    private const long Fat32Limit = 4_294_967_295;
    private const int MoveAttempts = 25;
    private const int MoveRetryMs = 200;
    private readonly string _folder;
    private readonly string _partial;

    private ReceivedFiles(string folder, string id)
    {
        _folder = folder;
        _partial = Path.Combine(folder, PartialFolder, id);
    }

    public static ReceivedFiles Create(string folder, string id)
    {
        if (!FileOfferId.IsValid(id)) throw new InvalidDataException("The offer has no valid identifier.");
        var files = new ReceivedFiles(folder, id);
        Directory.CreateDirectory(Path.Combine(folder, PartialFolder)).Attributes |= FileAttributes.Hidden;
        files.Delete();
        Directory.CreateDirectory(files._partial);
        return files;
    }

    public static void DeleteLeftovers(string folder)
    {
        var partial = new DirectoryInfo(Path.Combine(folder, PartialFolder));
        if (!partial.Exists || partial.LinkTarget is not null) return;
        foreach (var transfer in partial.EnumerateDirectories().Where(transfer => FileOfferId.IsValid(transfer.Name)))
            new ReceivedFiles(folder, transfer.Name).Delete();
    }

    public static FileTransferProblem? ProblemFor(string folder, FileList list)
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!);
            if (drive.DriveFormat == "FAT32" && list.Items.Any(item => item.Size > Fat32Limit)) return FileTransferProblem.FileTooLarge;
            return drive.AvailableFreeSpace < list.TotalSize ? FileTransferProblem.NoSpace : null;
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void AddFolder(string path) => Directory.CreateDirectory(PathOf(path));

    public SafeFileHandle AddFile(string path) =>
        File.OpenHandle(PathOf(path), FileMode.CreateNew, FileAccess.Write, FileShare.None, FileOptions.Asynchronous);

    public void Finish(FileItem item, SafeFileHandle file)
    {
        var path = PathOf(item.Path);
        if (item.Zone is { } zone) Mark(path, zone);
        try
        {
            File.SetLastWriteTimeUtc(file, item.ModifiedUtc);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return;
        }
    }

    public void Remove(string path) => File.Delete(PathOf(path));

    public IReadOnlyList<string> Publish(IEnumerable<FileItem> items, ICollection<string> missing)
    {
        var published = new List<string>();
        foreach (var item in items.Where(item => FileNames.ParentOf(item.Path) is null))
        {
            var source = PathOf(item.Path);
            if (!Path.Exists(source)) continue;
            try
            {
                published.Add(Move(source, item.Path, item.IsFolder));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                missing.Add(item.Path);
            }
        }
        Delete();
        return published;
    }

    public void Delete()
    {
        try
        {
            if (Directory.Exists(_partial)) Directory.Delete(_partial, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }
    }

    private static void Mark(string path, int zone)
    {
        try
        {
            File.WriteAllText(path + MarkStream, $"[ZoneTransfer]\r\nZoneId={zone}\r\n");
        }
        catch (Exception error) when (error is NotSupportedException || error.HResult is InvalidName or InvalidParameter)
        {
            return;
        }
    }

    private string Move(string source, string name, bool isFolder)
    {
        var attempts = 0;
        foreach (var target in FileNames.Free(_folder, name, isFolder))
        {
            while (!Path.Exists(target))
            {
                try
                {
                    if (isFolder) Directory.Move(source, target);
                    else File.Move(source, target);
                    return target;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException && !Path.Exists(target)
                    && ++attempts < MoveAttempts)
                {
                    Thread.Sleep(MoveRetryMs);
                }
                catch (IOException) when (Path.Exists(target))
                {
                    break;
                }
            }
        }
        throw new IOException("No free name was found.");
    }

    private string PathOf(string path) => FileNames.Under(_partial, path);
}
