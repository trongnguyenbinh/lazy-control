namespace LazyControl;

public static class UiTheme
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";

    public static IReadOnlyList<string> All { get; } = [System, Light, Dark];

    public static string From(string? saved) => saved is not null && All.Contains(saved) ? saved : System;
}
