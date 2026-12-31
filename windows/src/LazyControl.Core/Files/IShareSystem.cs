namespace LazyControl.Core;

public enum FolderRight { Read, Change }

public sealed record ShareRight(string Account, FolderRight Right);

public sealed record FolderFindings(IReadOnlyList<string> Links, IReadOnlyList<string> Unchanged);

public interface IShareSystem
{
    IReadOnlyList<string> WriteAccess(string folder, IReadOnlyList<ShareRight> rights);
    FolderFindings Check(string folder, string path, CancellationToken stop);
    void ChangePassword(string account, string from, string to);
}
