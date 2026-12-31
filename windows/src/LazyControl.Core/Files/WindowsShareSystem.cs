using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace LazyControl.Core;

public sealed class WindowsShareSystem : IShareSystem
{
    public IReadOnlyList<string> WriteAccess(string folder, IReadOnlyList<ShareRight> rights)
    {
        var known = new List<AccountRight>();
        var missing = new List<string>();
        foreach (var right in rights)
        {
            if (IdentifierOf(right.Account) is { } identifier) known.Add(new(identifier, right.Right));
            else missing.Add(right.Account);
        }
        FolderAccess.Write(folder, known);
        return missing;
    }

    public FolderFindings Check(string folder, string path, CancellationToken stop) => FolderAccess.Check(folder, path, stop);

    public void ChangePassword(string account, string from, string to)
    {
        var error = NetUserChangePassword(Environment.MachineName, account, from, to);
        if (error != 0) throw new Win32Exception(error);
    }

    private static SecurityIdentifier? IdentifierOf(string account)
    {
        try
        {
            return (SecurityIdentifier)new NTAccount(Environment.MachineName, account).Translate(typeof(SecurityIdentifier));
        }
        catch (IdentityNotMappedException)
        {
            return null;
        }
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetUserChangePassword(string computer, string account, string from, string to);
}
