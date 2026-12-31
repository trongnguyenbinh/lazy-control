using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class ShareGuardTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("lazycontrol-guard-").FullName;
    private readonly string _folder;
    private readonly SharedFolder _shared;
    private readonly ShareGuard _guard;

    public ShareGuardTests()
    {
        _folder = Path.Combine(_root, "Lazy Control Shared");
        FolderAccess.Create(_folder);
        _shared = new(new SharedFolderStore(Path.Combine(_root, "shared-folder.json")), new WindowsShareSystem(), isOn: true, TimeProvider.System);
        _guard = new(_shared);
        _shared.SetFolder(_folder);
    }

    public void Dispose()
    {
        _guard.Dispose();
        _shared.Dispose();
        foreach (var link in new DirectoryInfo(_root).EnumerateDirectories("*", SearchOption.AllDirectories).Where(each => each.LinkTarget is not null).ToList())
            link.Delete();
        Directory.Delete(_root, true);
    }

    [Fact]
    public async Task A_link_is_found_while_the_app_runs_and_its_end_too()
    {
        await _shared.Settled();
        var outside = Directory.CreateDirectory(Path.Combine(_root, "outside")).FullName;
        var link = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "sub")).FullName, "out");
        using (var made = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{outside}\"") { CreateNoWindow = true })!)
            await made.WaitForExitAsync();

        await Until(() => _shared.Links.SequenceEqual([link]));
        Directory.Delete(link);

        await Until(() => _shared.Links.Count == 0);
    }

    [Fact]
    public async Task A_file_that_is_moved_in_takes_over_the_list()
    {
        await _shared.Settled();
        var outside = Path.Combine(_root, "report.txt");
        File.WriteAllText(outside, "text");
        var list = new FileInfo(outside).GetAccessControl();
        list.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), FileSystemRights.Modify, AccessControlType.Allow));
        new FileInfo(outside).SetAccessControl(list);
        var inside = Path.Combine(_folder, "report.txt");

        File.Move(outside, inside);

        await Until(() => new FileInfo(inside).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().All(rule => rule.IsInherited && rule.IdentityReference.Value != "S-1-5-11"));
        Assert.False(_shared.HasProblem);
    }

    [Fact]
    public async Task A_folder_that_goes_away_is_noticed()
    {
        await _shared.Settled();

        Directory.Delete(_folder, true);

        await Until(() => _shared.HasProblem);
    }

    [Fact]
    public async Task A_folder_that_is_renamed_is_noticed_and_its_return_too()
    {
        await _shared.Settled();
        var elsewhere = Path.Combine(_root, "Renamed");

        Directory.Move(_folder, elsewhere);
        await Until(() => _shared.HasProblem);

        Directory.Move(elsewhere, _folder);
        _shared.CheckAgain();
        await Until(() => !_shared.HasProblem);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }
}
