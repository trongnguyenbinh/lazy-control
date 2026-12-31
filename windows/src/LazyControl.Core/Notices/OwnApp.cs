namespace LazyControl.Core;

internal static class OwnApp
{
    private const string Name = "Lazy Control";
    private const string FileName = "LazyControl";

    public static bool Is(string appId, string app) => app.Equals(Name, StringComparison.OrdinalIgnoreCase)
        || appId.Split('\\', '/')[^1].StartsWith(FileName, StringComparison.OrdinalIgnoreCase);
}
