using System.Security.AccessControl;
using System.Security.Principal;

namespace LazyControl.Core;

public sealed record AccountRight(SecurityIdentifier Account, FolderRight Right);

public static class FolderAccess
{
    private const int FullControl = 0x1F01FF;
    private const int ReadList = 0x120000;
    private const int ReadFiles = 0x1200A9;
    private const int ChangeFiles = 0x1301BF;
    private const string Owner = "S-1-3-4";
    private const string System = "S-1-5-18";
    private const string Administrators = "S-1-5-32-544";
    private const string EmptyList = "D:";
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    public static void Create(string folder)
    {
        if (Path.Exists(folder)) throw new IOException("The folder exists.");
        new DirectoryInfo(folder).Create(ListFor([]));
        if (!IsOurs(folder)) throw new IOException("The folder did not take the access list.");
    }

    public static void Write(string folder, IReadOnlyList<AccountRight> rights)
    {
        var target = new DirectoryInfo(folder);
        if (!target.Exists) throw new DirectoryNotFoundException("The shared folder is gone.");
        if (IsLink(target)) throw new IOException("The shared folder is a link.");
        if (IsOurs(folder))
        {
            target.SetAccessControl(ListFor(rights));
            return;
        }
        RemoveOurEntries(target);
        if (rights.Count > 0) throw new InvalidDataException("The shared folder has another access list.");
    }

    public static bool IsOurs(string folder)
    {
        try
        {
            var target = new DirectoryInfo(folder);
            if (!target.Exists || IsLink(target)) return false;
            var list = target.GetAccessControl(AccessControlSections.Access);
            var entries = EntriesOf(list);
            return list.AreAccessRulesProtected && entries.IsSupersetOf(BaseEntries()) && entries.Except(BaseEntries()).All(IsOfOurAccount);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static FolderFindings Check(string folder, string? path = null, CancellationToken stop = default)
    {
        var links = new List<string>();
        var unchanged = new List<string>();
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("The shared folder is gone.");
        if (!IsOurs(folder)) throw new InvalidDataException("The shared folder has another access list.");
        var wanted = EntriesOf(new DirectoryInfo(folder).GetAccessControl(AccessControlSections.Access));
        var waiting = new Stack<FileSystemInfo>();
        if (path is null || path == folder) AddContent(new DirectoryInfo(folder), waiting, unchanged);
        else if (SharePlace.IsInside(path, folder) && FirstLink(path, folder) is { } above) links.Add(above);
        else if (SharePlace.IsInside(path, folder) && Path.Exists(path)) waiting.Push(Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path));

        while (waiting.TryPop(out var entry))
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                if (IsLink(entry))
                {
                    links.Add(entry.FullName);
                    continue;
                }
                if (!TakesOver(entry, wanted))
                {
                    Reset(entry);
                    if (!TakesOver(entry, wanted)) unchanged.Add(entry.FullName);
                }
                if (entry is DirectoryInfo inner) AddContent(inner, waiting, unchanged);
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                unchanged.Add(entry.FullName);
            }
        }
        return new(links, unchanged);
    }

    private static void RemoveOurEntries(DirectoryInfo folder)
    {
        var list = folder.GetAccessControl(AccessControlSections.Access);
        var ours = EntriesOf(list).Select(entry => entry.Account).Distinct().Where(IsOurAccount).ToList();
        if (ours.Count == 0) return;
        foreach (var account in ours) list.PurgeAccessRules(new SecurityIdentifier(account));
        folder.SetAccessControl(list);
    }

    private static void AddContent(DirectoryInfo folder, Stack<FileSystemInfo> waiting, List<string> unchanged)
    {
        try
        {
            foreach (var entry in folder.EnumerateFileSystemInfos("*", Everything)) waiting.Push(entry);
        }
        catch (UnauthorizedAccessException)
        {
            unchanged.Add(folder.FullName);
        }
    }

    private static string? FirstLink(string path, string folder)
    {
        string? found = null;
        for (var above = Path.GetDirectoryName(path); above is not null && above.Length > folder.Length; above = Path.GetDirectoryName(above))
            if (Directory.Exists(above) && IsLink(new DirectoryInfo(above))) found = above;
        return found;
    }

    private static bool IsLink(FileSystemInfo entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static bool TakesOver(FileSystemInfo entry, HashSet<Entry> wanted)
    {
        var list = ListOf(entry);
        var rules = list.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        return !list.AreAccessRulesProtected && rules.All(rule => rule.IsInherited)
            && EntriesOf(list).SetEquals(entry is DirectoryInfo ? wanted : wanted.Select(each => each with { Reach = InheritanceFlags.None }));
    }

    private static void Reset(FileSystemInfo entry)
    {
        if (entry is DirectoryInfo folder)
        {
            var list = new DirectorySecurity();
            list.SetSecurityDescriptorSddlForm(EmptyList, AccessControlSections.Access);
            folder.SetAccessControl(list);
            return;
        }
        var fileList = new FileSecurity();
        fileList.SetSecurityDescriptorSddlForm(EmptyList, AccessControlSections.Access);
        ((FileInfo)entry).SetAccessControl(fileList);
    }

    private static FileSystemSecurity ListOf(FileSystemInfo entry) => entry is DirectoryInfo folder
        ? folder.GetAccessControl(AccessControlSections.Access)
        : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);

    private static DirectorySecurity ListFor(IReadOnlyList<AccountRight> rights)
    {
        var entries = BaseEntries().Concat(rights.Select(right => new Entry(right.Account.Value, MaskOf(right.Right))));
        var list = new DirectorySecurity();
        list.SetSecurityDescriptorSddlForm("D:P" + string.Concat(entries.Select(entry => $"(A;OICI;0x{entry.Mask:x};;;{entry.Account})")),
            AccessControlSections.Access);
        return list;
    }

    private static HashSet<Entry> BaseEntries() =>
    [
        new(WindowsIdentity.GetCurrent().User!.Value, FullControl), new(System, FullControl), new(Administrators, FullControl), new(Owner, ReadList)
    ];

    private static HashSet<Entry> EntriesOf(FileSystemSecurity list) =>
        list.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Select(rule => new Entry(rule.IdentityReference.Value, (int)rule.FileSystemRights, rule.AccessControlType, rule.InheritanceFlags, rule.PropagationFlags))
            .ToHashSet();

    private static bool IsOfOurAccount(Entry entry) =>
        entry == new Entry(entry.Account, entry.Mask) && entry.Mask is (ReadFiles or ChangeFiles) && IsOurAccount(entry.Account);

    private static bool IsOurAccount(string account)
    {
        var sid = new SecurityIdentifier(account);
        if (!sid.IsAccountSid() || sid.AccountDomainSid != LocalAccounts.Domain) return false;
        try
        {
            return ShareAccount.IsName(((NTAccount)sid.Translate(typeof(NTAccount))).Value.Split('\\')[^1]);
        }
        catch (IdentityNotMappedException)
        {
            return true;
        }
    }

    private static int MaskOf(FolderRight right) => right == FolderRight.Change ? ChangeFiles : ReadFiles;

    private sealed record Entry(
        string Account,
        int Mask,
        AccessControlType Type = AccessControlType.Allow,
        InheritanceFlags Reach = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
        PropagationFlags Propagation = PropagationFlags.None);
}
