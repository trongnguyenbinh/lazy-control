namespace LazyControl.Core;

public enum ShellKind { PowerShell, Pwsh, Cmd }

public sealed record ShellFolders(string System, string Programs);

public sealed record ShellStart(ShellKind Kind, string Program, string Arguments)
{
    public string CommandLine => Arguments.Length == 0 ? $"\"{Program}\"" : $"\"{Program}\" {Arguments}";

    public override string ToString() => nameof(ShellStart);
}

public static class ShellChoice
{
    private const string NoLogo = "-NoLogo";

    public static IReadOnlyList<ShellStart> Find(ShellFolders folders, Func<string, bool> exists, bool allowsCommandPrompt)
    {
        ShellStart[] shells =
        [
            new(ShellKind.PowerShell, Path.Combine(folders.System, "WindowsPowerShell", "v1.0", "powershell.exe"), NoLogo),
            new(ShellKind.Pwsh, Path.Combine(folders.Programs, "PowerShell", "7", "pwsh.exe"), NoLogo),
            new(ShellKind.Cmd, Path.Combine(folders.System, "cmd.exe"), "")
        ];
        return shells.Where(shell => (shell.Kind != ShellKind.Cmd || allowsCommandPrompt)
            && Path.IsPathFullyQualified(shell.Program) && exists(shell.Program)).ToList();
    }

    public static string NameOf(ShellKind kind) => kind switch
    {
        ShellKind.PowerShell => "powershell",
        ShellKind.Pwsh => "pwsh",
        ShellKind.Cmd => "cmd",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static ShellKind? KindOf(string name) => name switch
    {
        "powershell" => ShellKind.PowerShell,
        "pwsh" => ShellKind.Pwsh,
        "cmd" => ShellKind.Cmd,
        _ => null
    };
}
