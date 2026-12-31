using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

public sealed class ShellChoiceTests
{
    private static readonly ShellFolders Folders = new(@"C:\Windows\System32", @"C:\Program Files");

    [Fact]
    public void The_three_shells_start_from_fixed_places_with_fixed_arguments()
    {
        var shells = ShellChoice.Find(Folders, _ => true, allowsCommandPrompt: true);

        Assert.Equal(
        [
            new(ShellKind.PowerShell, @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", "-NoLogo"),
            new(ShellKind.Pwsh, @"C:\Program Files\PowerShell\7\pwsh.exe", "-NoLogo"),
            new(ShellKind.Cmd, @"C:\Windows\System32\cmd.exe", "")
        ], shells);
        Assert.Equal("""
            "C:\Program Files\PowerShell\7\pwsh.exe" -NoLogo
            """, shells[1].CommandLine);
        Assert.Equal("""
            "C:\Windows\System32\cmd.exe"
            """, shells[2].CommandLine);
    }

    [Fact]
    public void The_text_of_the_value_does_not_name_the_shell() =>
        Assert.Equal("ShellStart", ShellChoice.Find(Folders, _ => true, allowsCommandPrompt: true)[0].ToString());

    [Fact]
    public void Only_shells_that_exist_and_are_allowed_are_offered()
    {
        Assert.Equal([ShellKind.PowerShell, ShellKind.Cmd], Kinds(ShellChoice.Find(Folders, path => !path.Contains("pwsh"), allowsCommandPrompt: true)));
        Assert.Equal([ShellKind.PowerShell, ShellKind.Pwsh], Kinds(ShellChoice.Find(Folders, _ => true, allowsCommandPrompt: false)));
        Assert.Empty(ShellChoice.Find(Folders, _ => false, allowsCommandPrompt: true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("System32")]
    [InlineData(@"\System32")]
    [InlineData("C:System32")]
    public void A_folder_that_windows_did_not_name_fully_starts_nothing(string system) =>
        Assert.Equal([ShellKind.Pwsh], Kinds(ShellChoice.Find(Folders with { System = system }, _ => true, allowsCommandPrompt: true)));

    [Theory]
    [InlineData("powershell", ShellKind.PowerShell)]
    [InlineData("pwsh", ShellKind.Pwsh)]
    [InlineData("cmd", ShellKind.Cmd)]
    [InlineData("later-shell", null)]
    [InlineData("0", null)]
    public void Names_of_the_contract_become_shells(string name, ShellKind? kind) => Assert.Equal(kind, ShellChoice.KindOf(name));

    private static IEnumerable<ShellKind> Kinds(IReadOnlyList<ShellStart> shells) => shells.Select(shell => shell.Kind);
}
