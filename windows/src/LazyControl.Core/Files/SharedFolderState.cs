namespace LazyControl.Core;

public sealed record SharedFolderState(
    string? Folder,
    string? SharedAt,
    IReadOnlyList<string> ToClose,
    IReadOnlyList<SharedDevice> Devices)
{
    public static readonly SharedFolderState Empty = new(null, null, [], []);

    public bool NeedsSetup => Folder is not null && (Devices.Any(device => device.NeedsSetup)
        || Folder != SharedAt && Devices.Any(device => device.Right is not null));

    public SharedDevice? Active(string account) => Devices.FirstOrDefault(device => device.Account == account && device.Right is not null);

    public SharedFolderState At(string folder) => folder == Folder ? this : this with
    {
        Folder = folder, ToClose = [.. ToClose.Append(Folder).OfType<string>().Where(old => old != folder).Distinct()]
    };

    public SharedFolderState With(SharedDevice device) => Devices.Any(other => other.Account == device.Account)
        ? Change(device.Account, _ => device)
        : this with { Devices = [.. Devices, device] };

    public SharedFolderState Change(string account, Func<SharedDevice, SharedDevice?> change) =>
        ChangeAll(device => device.Account == account ? change(device) : device);

    public SharedFolderState ChangeAll(Func<SharedDevice, SharedDevice?> change) =>
        this with { Devices = [.. Devices.Select(change).OfType<SharedDevice>()] };

    public SharedFolderState SetUp(ShareSetupPlan plan)
    {
        var passwords = plan.Accounts.ToDictionary(account => account.Name, account => account.Password);
        var known = ChangeAll(device => passwords.TryGetValue(device.Account, out var password) ? device.SetUpWith(password) : device.WithoutAccount());
        var forgotten = plan.Accounts.Where(account => Devices.All(device => device.Account != account.Name))
            .Select(account => new SharedDevice(account.Name, account.Name, null, null, account.Password, ShareAccount.NewPassword(), true));
        return known with { SharedAt = plan.Folder, Devices = [.. known.Devices, .. forgotten] };
    }

    public SharedFolderState WithoutSetup() => ChangeAll(device => device.WithoutAccount()) with { SharedAt = null };
}

public sealed record ShareSetupPlan(string Folder, IReadOnlyList<ShareAccount> Accounts);

public sealed record ShareAccess(FolderRight Right, string Account, string Password)
{
    public override string ToString() => $"{Account}, {Right}";
}
