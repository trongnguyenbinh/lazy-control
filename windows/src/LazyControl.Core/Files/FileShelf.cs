namespace LazyControl.Core;

public sealed record FileShelfInfo(int Number, string? Address, string Name, int Count, bool IsFetching);

internal sealed class OwnShelfEntry(int number, IReadOnlyList<string> paths)
{
    public int Number => number;
    public IReadOnlyList<string> Paths => paths;
    public string Name { get; } = Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0]));
    public HashSet<string> Declined { get; } = [];
}

internal sealed class PeerShelfEntry(int number, string address, string id, string name, int count)
{
    public int Number => number;
    public string Address => address;
    public string Id => id;
    public string Name => name;
    public int Count => count;
    public bool WasAllowed { get; set; }
    public bool IsConfirmed { get; set; } = true;
    public bool IsOpen { get; set; } = true;
}
