using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalAccessTests
{
    private static readonly TerminalPermission Given = new TerminalPermission(IsPc: true).Given();
    private static readonly TerminalAccess Open = new()
    {
        IsOn = true, HasBar = true, IsLocked = false, Policy = new(null, AllowsCommandPrompt: true, AllowsViewing: true),
        Shells = [ShellKind.PowerShell, ShellKind.Cmd]
    };

    [Fact]
    public void Everything_together_gives_a_terminal()
    {
        Assert.Equal(TerminalState.Ready, Open.StateFor(Given));
        Assert.Null(Open.RefusalFor(Given, ShellKind.Cmd, new(0, 0, 0)));
    }

    [Fact]
    public void Nothing_is_offered_at_first()
    {
        Assert.Equal(TerminalState.Off, new TerminalAccess().StateFor(Given));
        Assert.Equal(TerminalState.Prevented, new TerminalAccess { IsOn = true }.StateFor(Given));
    }

    [Fact]
    public void An_unknown_lock_state_counts_as_locked()
    {
        var access = new TerminalAccess { IsOn = true, HasBar = true, Policy = Open.Policy, Shells = [ShellKind.Cmd] };

        Assert.Equal(TerminalState.Locked, access.StateFor(Given));
        Assert.Equal(TerminalRefusal.Locked, access.RefusalFor(Given, ShellKind.Cmd, new(0, 0, 0)));
    }

    [Theory]
    [InlineData("switch", TerminalState.Off, TerminalRefusal.NotAllowed)]
    [InlineData("permission", TerminalState.Off, TerminalRefusal.NotAllowed)]
    [InlineData("phone", TerminalState.Off, TerminalRefusal.NotAllowed)]
    [InlineData("stop", TerminalState.Off, TerminalRefusal.NotAllowed)]
    [InlineData("bar", TerminalState.Prevented, TerminalRefusal.NotAllowed)]
    [InlineData("policy", TerminalState.Prevented, TerminalRefusal.NotAllowed)]
    [InlineData("shells", TerminalState.Prevented, TerminalRefusal.NotAllowed)]
    [InlineData("lock", TerminalState.Locked, TerminalRefusal.Locked)]
    public void Each_missing_condition_alone_is_enough(string missing, TerminalState state, TerminalRefusal refusal)
    {
        var (access, permission) = Without(missing, Open, Given);

        Assert.Equal(state, access.StateFor(permission));
        Assert.Equal(refusal, access.RefusalFor(permission, ShellKind.PowerShell, new(0, 0, 0)));
    }

    [Theory]
    [InlineData("lock", "bar", TerminalState.Prevented)]
    [InlineData("lock", "switch", TerminalState.Off)]
    [InlineData("lock", "stop", TerminalState.Off)]
    [InlineData("policy", "permission", TerminalState.Off)]
    public void What_ends_a_terminal_counts_before_what_pauses_it(string first, string second, TerminalState state)
    {
        var (access, permission) = Without(first, Open, Given);
        (access, permission) = Without(second, access, permission);

        Assert.Equal(state, access.StateFor(permission));
    }

    [Theory]
    [InlineData(ShellKind.Pwsh)]
    [InlineData(null)]
    public void A_shell_that_is_not_there_is_unavailable(ShellKind? shell) =>
        Assert.Equal(TerminalRefusal.Unavailable, Open.RefusalFor(Given, shell, new(0, 0, 0)));

    [Theory]
    [InlineData(3, 3, 59, null)]
    [InlineData(4, 0, 0, TerminalRefusal.Busy)]
    [InlineData(0, 4, 4, TerminalRefusal.Busy)]
    [InlineData(0, 0, 60, TerminalRefusal.Busy)]
    public void The_number_of_terminals_is_limited(int open, int inTenSeconds, int inAnHour, TerminalRefusal? refusal) =>
        Assert.Equal(refusal, Open.RefusalFor(Given, ShellKind.Cmd, new(open, inTenSeconds, inAnHour)));

    [Fact]
    public void A_stop_lasts_until_the_user_allows_again_or_gives_the_permission_anew()
    {
        var stopped = Given.Stopped();

        Assert.False(stopped.Allows);
        Assert.True(stopped.IsStopped);
        Assert.True(stopped.AllowedAgain().Allows);
        Assert.True(stopped.Removed().Given().Allows);
        Assert.False(stopped.Removed().IsStopped);
        Assert.False(stopped.Removed().AllowedAgain().Allows);
    }

    [Fact]
    public void Pairing_again_takes_the_permission_away()
    {
        Assert.False(Given.PairedAgain().Allows);
        Assert.Equal(new TerminalPermission(IsPc: true), Given.Stopped().PairedAgain());
    }

    [Fact]
    public void A_phone_never_has_the_permission()
    {
        Assert.False(new TerminalPermission(IsPc: false).Given().Allows);
        Assert.False(new TerminalPermission(IsPc: false, IsGiven: true).Allows);
        Assert.Equal(new TerminalPermission(IsPc: false), Given.OfKind(isPc: false));
        Assert.False(Given.OfKind(isPc: false).OfKind(isPc: true).Allows);
        Assert.True(Given.OfKind(isPc: true).Allows);
    }

    private static (TerminalAccess, TerminalPermission) Without(string missing, TerminalAccess access, TerminalPermission permission) => missing switch
    {
        "switch" => (access with { IsOn = false }, permission),
        "permission" => (access, permission.Removed()),
        "phone" => (access, permission.OfKind(isPc: false)),
        "stop" => (access, permission.Stopped()),
        "bar" => (access with { HasBar = false }, permission),
        "policy" => (access with { Policy = access.Policy with { Block = TerminalBlock.Elevated } }, permission),
        "shells" => (access with { Shells = [] }, permission),
        "lock" => (access with { IsLocked = true }, permission),
        _ => throw new ArgumentException(missing)
    };
}
