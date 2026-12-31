using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

public sealed class PcPolicyTests
{
    private static readonly PcReadings Private = new()
    {
        IsElevated = false, IsAdministrator = true, IsInDomain = false, IsInEntra = false, IsManaged = false,
        ConsentPromptBehaviorAdmin = PolicyValue.Of(5), PromptOnSecureDesktop = PolicyValue.Of(1),
        AllowRemoteShellAccess = PolicyValue.Missing, DisableCommandPrompt = PolicyValue.Missing, AllowTerminal = PolicyValue.Missing
    };

    [Fact]
    public void A_private_pc_with_the_usual_settings_offers_everything()
    {
        Assert.Equal(new PcPolicy(null, true, true), PcPolicy.Decide(Private));
        Assert.Equal(new PcPolicy(null, true, true),
            PcPolicy.Decide(Private with { ConsentPromptBehaviorAdmin = PolicyValue.Missing, PromptOnSecureDesktop = PolicyValue.Missing }));
    }

    [Fact]
    public void Without_any_answer_of_windows_nothing_is_allowed()
    {
        var policy = PcPolicy.Decide(new PcReadings());

        Assert.NotNull(policy.Block);
        Assert.False(policy.AllowsCommandPrompt);
        Assert.False(policy.AllowsViewing);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void An_elevated_app_offers_no_terminal(bool? isElevated) =>
        Assert.Equal(TerminalBlock.Elevated, PcPolicy.Decide(Private with { IsElevated = isElevated }).Block);

    [Fact]
    public void An_administrator_whom_windows_does_not_ask_gets_no_terminal()
    {
        var silent = Private with { ConsentPromptBehaviorAdmin = PolicyValue.Of(0) };

        Assert.Equal(TerminalBlock.ElevatesWithoutAsking, PcPolicy.Decide(silent).Block);
        Assert.Equal(TerminalBlock.ElevatesWithoutAsking, PcPolicy.Decide(silent with { IsAdministrator = null }).Block);
        Assert.Null(PcPolicy.Decide(silent with { IsAdministrator = false }).Block);
        Assert.Equal(TerminalBlock.ElevatesWithoutAsking, PcPolicy.Decide(Private with { ConsentPromptBehaviorAdmin = PolicyValue.Failed }).Block);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_question_on_the_normal_desktop_prevents_terminals_for_everybody(bool isAdministrator)
    {
        var user = Private with { IsAdministrator = isAdministrator };

        Assert.Equal(TerminalBlock.AsksOnNormalDesktop, PcPolicy.Decide(user with { PromptOnSecureDesktop = PolicyValue.Of(0) }).Block);
        Assert.Equal(TerminalBlock.AsksOnNormalDesktop, PcPolicy.Decide(user with { PromptOnSecureDesktop = PolicyValue.Failed }).Block);
    }

    [Fact]
    public void A_policy_against_remote_shells_wins_over_the_administrators_permission()
    {
        var forbidden = Private with { AllowRemoteShellAccess = PolicyValue.Of(0), AllowTerminal = PolicyValue.Of(1) };

        Assert.Equal(new PcPolicy(TerminalBlock.Policy, true, true), PcPolicy.Decide(forbidden));
        Assert.Equal(TerminalBlock.Policy, PcPolicy.Decide(Private with { AllowRemoteShellAccess = PolicyValue.Failed }).Block);
        Assert.Null(PcPolicy.Decide(Private with { AllowRemoteShellAccess = PolicyValue.Of(1) }).Block);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_policy_against_the_command_prompt_takes_only_this_shell_away(int value)
    {
        Assert.Equal(new PcPolicy(null, false, true), PcPolicy.Decide(Private with { DisableCommandPrompt = PolicyValue.Of(value) }));
        Assert.False(PcPolicy.Decide(Private with { DisableCommandPrompt = PolicyValue.Failed }).AllowsCommandPrompt);
        Assert.True(PcPolicy.Decide(Private with { DisableCommandPrompt = PolicyValue.Of(0) }).AllowsCommandPrompt);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(null, false, false)]
    [InlineData(false, null, false)]
    [InlineData(false, false, null)]
    public void A_pc_of_a_company_needs_its_administrator(bool? inDomain, bool? inEntra, bool? managed)
    {
        var company = Private with { IsInDomain = inDomain, IsInEntra = inEntra, IsManaged = managed };

        Assert.Equal(new PcPolicy(TerminalBlock.Organization, true, true), PcPolicy.Decide(company));
        Assert.Equal(TerminalBlock.Organization, PcPolicy.Decide(company with { AllowTerminal = PolicyValue.Of(2) }).Block);
        Assert.Null(PcPolicy.Decide(company with { AllowTerminal = PolicyValue.Of(1) }).Block);
        Assert.Equal(TerminalBlock.Elevated, PcPolicy.Decide(company with { AllowTerminal = PolicyValue.Of(1), IsElevated = true }).Block);
    }

    [Fact]
    public void The_value_0_turns_both_sides_off_on_every_pc()
    {
        Assert.Equal(new PcPolicy(TerminalBlock.Policy, true, false), PcPolicy.Decide(Private with { AllowTerminal = PolicyValue.Of(0) }));
        Assert.Equal(new PcPolicy(TerminalBlock.Policy, true, false), PcPolicy.Decide(Private with { AllowTerminal = PolicyValue.Failed }));
    }
}
