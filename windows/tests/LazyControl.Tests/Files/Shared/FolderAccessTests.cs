using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class FolderAccessTests : IDisposable
{
    private static readonly SecurityIdentifier User = WindowsIdentity.GetCurrent().User!;
    private static readonly string ThisPc = LocalAccounts.Domain.Value;
    private static readonly SecurityIdentifier Account = new($"{ThisPc}-4000001001");
    private static readonly SecurityIdentifier Second = new($"{ThisPc}-4000001002");
    private static readonly SecurityIdentifier Elsewhere = new("S-1-5-21-1-2-3-1001");
    private static readonly SecurityIdentifier SignedIn = new(WellKnownSidType.AuthenticatedUserSid, null);
    private readonly string _root = Directory.CreateTempSubdirectory("lazycontrol-access-").FullName;
    private readonly string _folder;

    public FolderAccessTests()
    {
        var open = new DirectoryInfo(_root).GetAccessControl();
        open.AddAccessRule(new(SignedIn, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(_root).SetAccessControl(open);
        _folder = Path.Combine(_root, "Lazy Control Shared");
        FolderAccess.Create(_folder);
    }

    public void Dispose()
    {
        foreach (var link in new DirectoryInfo(_root).EnumerateDirectories("*", SearchOption.AllDirectories).Where(each => each.LinkTarget is not null).ToList())
            link.Delete();
        Directory.Delete(_root, true);
    }

    [Fact]
    public void A_new_folder_takes_nothing_over_from_above()
    {
        Assert.True(new DirectoryInfo(_folder).GetAccessControl().AreAccessRulesProtected);
        Assert.Equal(new[] { "S-1-3-4 ReadPermissions, Synchronize", "S-1-5-18 FullControl", $"{User} FullControl", "S-1-5-32-544 FullControl" }.Order(StringComparer.Ordinal),
            RulesOf(_folder));
        Assert.True(FolderAccess.IsOurs(_folder));
    }

    [Fact]
    public void Rights_reach_everything_inside_and_go_away_again()
    {
        var file = AddFile(@"a\b\report.txt");

        FolderAccess.Write(_folder, [new(Account, FolderRight.Read), new(Second, FolderRight.Change)]);
        Assert.Contains($"{ThisPc}-4000001001 ReadAndExecute, Synchronize", RulesOf(file));
        Assert.Contains($"{ThisPc}-4000001002 Modify, Synchronize", RulesOf(file));
        Assert.DoesNotContain(RulesOf(file), rule => rule.StartsWith("S-1-5-11 "));
        Assert.True(FolderAccess.IsOurs(_folder));

        FolderAccess.Write(_folder, []);
        Assert.Equal(4, RulesOf(file).Count);
        Assert.Equal("text", File.ReadAllText(file));
    }

    [Fact]
    public void An_owner_may_only_read_the_access_list()
    {
        FolderAccess.Write(_folder, []);

        Assert.Contains("S-1-3-4 ReadPermissions, Synchronize", RulesOf(AddFile("mine.txt")));
    }

    [Fact]
    public void A_file_and_a_folder_that_were_moved_in_lose_their_old_list()
    {
        FolderAccess.Write(_folder, [new(Account, FolderRight.Read)]);
        var outside = Directory.CreateDirectory(Path.Combine(_root, "work", "deep")).Parent!.FullName;
        File.WriteAllText(Path.Combine(outside, "deep", "inner.txt"), "text");
        var single = Path.Combine(_root, "single.txt");
        File.WriteAllText(single, "text");
        var own = new FileInfo(single).GetAccessControl();
        own.AddAccessRule(new(SignedIn, FileSystemRights.FullControl, AccessControlType.Allow));
        new FileInfo(single).SetAccessControl(own);
        Directory.Move(outside, Path.Combine(_folder, "work"));
        File.Move(single, Path.Combine(_folder, "single.txt"));

        var found = FolderAccess.Check(_folder);

        Assert.Empty(found.Links);
        Assert.Empty(found.Unchanged);
        foreach (var path in new[] { "single.txt", "work", @"work\deep", @"work\deep\inner.txt" })
        {
            var rules = RulesOf(Path.Combine(_folder, path));
            Assert.Equal(5, rules.Count);
            Assert.DoesNotContain(rules, rule => rule.StartsWith("S-1-5-11 "));
        }
    }

    [Fact]
    public void A_protected_list_inside_is_replaced()
    {
        var file = AddFile("closed.txt");
        var closed = new FileSecurity();
        closed.SetAccessRuleProtection(true, false);
        closed.AddAccessRule(new(User, FileSystemRights.FullControl, AccessControlType.Allow));
        closed.AddAccessRule(new(SignedIn, FileSystemRights.Modify, AccessControlType.Allow));
        new FileInfo(file).SetAccessControl(closed);

        FolderAccess.Check(_folder);

        Assert.DoesNotContain(RulesOf(file), rule => rule.StartsWith("S-1-5-11 "));
        Assert.False(new FileInfo(file).GetAccessControl().AreAccessRulesProtected);
    }

    [Fact]
    public void A_link_is_reported_and_nothing_behind_it_is_touched()
    {
        var outside = Directory.CreateDirectory(Path.Combine(_root, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "private.txt"), "text");
        var before = RulesOf(outside).Concat(RulesOf(Path.Combine(outside, "private.txt"))).ToList();
        Directory.CreateDirectory(Path.Combine(_folder, "sub"));
        var link = Path.Combine(_folder, "sub", "out");
        MakeJunction(link, outside);

        FolderAccess.Write(_folder, [new(Account, FolderRight.Change)]);
        var found = FolderAccess.Check(_folder);
        FolderAccess.Write(_folder, []);

        Assert.Equal([link], found.Links);
        Assert.Equal(before, RulesOf(outside).Concat(RulesOf(Path.Combine(outside, "private.txt"))));
    }

    [Fact]
    public void A_folder_with_another_list_is_not_ours()
    {
        var other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        Assert.False(FolderAccess.IsOurs(other));

        var list = new DirectoryInfo(_folder).GetAccessControl();
        list.AddAccessRule(new(SignedIn, FileSystemRights.Read, AccessControlType.Allow));
        new DirectoryInfo(_folder).SetAccessControl(list);
        Assert.False(FolderAccess.IsOurs(_folder));
        Assert.False(FolderAccess.IsOurs(Path.Combine(_root, "missing")));
    }

    [Fact]
    public void Another_folder_with_the_same_name_gets_no_access_and_loses_only_our_accounts()
    {
        FolderAccess.Write(_folder, [new(Account, FolderRight.Read)]);
        var list = new DirectoryInfo(_folder).GetAccessControl();
        list.AddAccessRule(new(SignedIn, FileSystemRights.Read, AccessControlType.Allow));
        list.SetAccessRule(new(Account, FileSystemRights.FullControl, AccessControlType.Allow));
        new DirectoryInfo(_folder).SetAccessControl(list);

        Assert.Throws<InvalidDataException>(() => FolderAccess.Write(_folder, [new(Second, FolderRight.Change)]));

        var rules = RulesOf(_folder);
        Assert.Contains(rules, rule => rule.StartsWith("S-1-5-11 "));
        Assert.DoesNotContain(rules, rule => rule.StartsWith($"{ThisPc}-400000100"));
        FolderAccess.Write(_folder, []);
        Assert.Equal(rules, RulesOf(_folder));
    }

    [Fact]
    public void The_domain_of_this_pc_is_the_one_of_its_own_accounts()
    {
        var administrator = new SecurityIdentifier(WellKnownSidType.AccountAdministratorSid, LocalAccounts.Domain);

        Assert.StartsWith($@"{Environment.MachineName}\", administrator.Translate(typeof(NTAccount)).Value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void An_account_from_elsewhere_is_never_ours()
    {
        var list = new DirectoryInfo(_folder).GetAccessControl();
        list.AddAccessRule(new(Elsewhere, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(_folder).SetAccessControl(list);
        Assert.False(FolderAccess.IsOurs(_folder));

        FolderAccess.Write(_folder, []);

        Assert.Contains("S-1-5-21-1-2-3-1001 ReadAndExecute, Synchronize", RulesOf(_folder));
    }

    [Fact]
    public void A_check_can_be_stopped()
    {
        AddFile("report.txt");

        Assert.Throws<OperationCanceledException>(() => FolderAccess.Check(_folder, null, new CancellationToken(true)));
    }

    [Fact]
    public void A_folder_that_exists_is_not_made_again()
    {
        Assert.Throws<IOException>(() => FolderAccess.Create(_folder));
        Assert.Throws<DirectoryNotFoundException>(() => FolderAccess.Write(Path.Combine(_root, "missing"), []));
    }

    private string AddFile(string name)
    {
        var path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "text");
        return path;
    }

    private static List<string> RulesOf(string path)
    {
        FileSystemSecurity list = Directory.Exists(path) ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
        return list.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Select(rule => $"{rule.IdentityReference} {rule.FileSystemRights}").Order(StringComparer.Ordinal).ToList();
    }

    private static void MakeJunction(string link, string target)
    {
        using var made = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true })!;
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
    }
}
