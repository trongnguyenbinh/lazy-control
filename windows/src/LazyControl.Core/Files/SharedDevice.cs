using System.Text.RegularExpressions;

namespace LazyControl.Core;

public sealed partial record SharedDevice(
    string Account,
    string Name,
    string? PcId,
    FolderRight? Right,
    string Password,
    string? NewPassword,
    bool HasAccount)
{
    private const int MaxName = 64;

    public static SharedDevice Create(string name, string? pcId, FolderRight right, IEnumerable<string> takenAccounts)
    {
        string account;
        do account = ShareAccount.NewName();
        while (takenAccounts.Contains(account));
        return new(account, RemoteDevice.FromReportedName(account, name).Name, pcId, right, ShareAccount.NewPassword(), null, false);
    }

    public bool IsValid => ShareAccount.IsName(Account) && Name is { Length: > 0 and <= MaxName } && !string.IsNullOrWhiteSpace(Name)
        && (PcId is null || IsPcId(PcId)) && !string.IsNullOrEmpty(Password) && NewPassword != "";

    public bool NeedsSetup => HasAccount ? Right is null || NewPassword is not null : Right is not null;

    public ShareAccount WantedAccount => new(Account, NewPassword ?? Password);

    public static bool IsPcId(string id) => PcIdPattern().IsMatch(id);

    public SharedDevice? TakenAway() => HasAccount ? this with { Right = null, NewPassword = ShareAccount.NewPassword() } : null;

    public SharedDevice Renewed() => HasAccount
        ? this with { NewPassword = ShareAccount.NewPassword() }
        : this with { Password = ShareAccount.NewPassword() };

    public SharedDevice PasswordChanged(string password) => this with
    {
        Password = password, NewPassword = NewPassword == password ? null : NewPassword
    };

    public SharedDevice SetUpWith(string password) => this with
    {
        HasAccount = true, Password = password, NewPassword = WantedAccount.Password == password ? null : WantedAccount.Password
    };

    public SharedDevice? WithoutAccount() => Right is null ? null : this with { HasAccount = false, Password = WantedAccount.Password, NewPassword = null };

    public override string ToString() => Account;

    [GeneratedRegex(@"\Apc:[0-9a-f]{64}\z")]
    private static partial Regex PcIdPattern();
}
