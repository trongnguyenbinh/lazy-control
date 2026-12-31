namespace LazyControl;

public static class UiMenu
{
    private const char Separator = ',';

    public static IReadOnlyList<string> Groups { get; } = ["devices", "share", "screens", "control", "phone", "app"];

    public static IReadOnlyList<string> From(string? saved) => (saved ?? "").Split(Separator).Where(Groups.Contains).Distinct().ToList();

    public static string Save(IReadOnlyList<string> folded) => string.Join(Separator, folded);
}
