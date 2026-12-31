namespace LazyControl.Core;

public sealed record RemoteDevice(string Address, string Name)
{
    private const int MaxNameLength = 64;

    public static RemoteDevice FromReportedName(string address, string reportedName)
    {
        var name = Clean(reportedName, MaxNameLength);
        return new(address, name.Length > 0 ? name : address);
    }

    public static string Clean(string reported, int maxLength)
    {
        var name = string.Concat(reported.Where(c => !char.IsControl(c))).Trim();
        return name.Length <= maxLength ? name : name[..(char.IsHighSurrogate(name[maxLength - 1]) ? maxLength - 1 : maxLength)].TrimEnd();
    }
}

public interface IHidLink
{
    IReadOnlyList<RemoteDevice> Devices { get; }
    event Action? DevicesChanged;
    Task SendAsync(string address, byte reportId, byte[] report);
}
