using LazyControl.Core;

namespace LazyControl.Tests.Files.Shared;

internal sealed class QuietSystem : IShareSystem
{
    public IReadOnlyList<string> WriteAccess(string folder, IReadOnlyList<ShareRight> rights) => [];

    public FolderFindings Check(string folder, string path, CancellationToken stop) => new([], []);

    public void ChangePassword(string account, string from, string to)
    {
    }
}
