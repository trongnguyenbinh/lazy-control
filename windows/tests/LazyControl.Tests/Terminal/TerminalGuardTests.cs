using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalGuardTests
{
    private readonly ManualClock _clock = new();
    private readonly TerminalGuard _guard;

    public TerminalGuardTests() => _guard = new(_clock);

    [Fact]
    public void A_command_right_after_a_real_press_needs_no_question()
    {
        _guard.Pressed(isInjected: false);
        _clock.Advance(1);

        Assert.Equal(new GuardAnswer(GuardStep.CarryOut), _guard.Ask());
    }

    [Fact]
    public void A_press_older_than_a_second_needs_the_question()
    {
        _guard.Pressed(isInjected: false);
        _clock.Advance(1.001);

        Assert.Equal(new GuardAnswer(GuardStep.CountDown, 10), _guard.Ask());
    }

    [Fact]
    public void No_press_needs_the_question() => Assert.Equal(new GuardAnswer(GuardStep.CountDown, 10), _guard.Ask());

    [Fact]
    public void The_last_press_decides()
    {
        _guard.Pressed(isInjected: false);
        _guard.Pressed(isInjected: true);
        Assert.Equal(GuardStep.CountDown, _guard.Ask().Step);

        _guard.Pressed(isInjected: false);
        Assert.Equal(GuardStep.CarryOut, _guard.Ask().Step);
    }

    [Fact]
    public void Commands_are_refused_during_control_and_for_60_s_after_it()
    {
        _guard.SetControlled(true);
        _guard.Pressed(isInjected: false);
        Assert.Equal(new GuardAnswer(GuardStep.Refuse, 60), _guard.Ask());

        _guard.SetControlled(false);
        _clock.Advance(0.5);
        Assert.Equal(new GuardAnswer(GuardStep.Refuse, 60), _guard.Ask());
        _clock.Advance(59);
        _guard.Pressed(isInjected: false);
        Assert.Equal(new GuardAnswer(GuardStep.Refuse, 1), _guard.Ask());
        _clock.Advance(0.5);
        Assert.Equal(GuardStep.CarryOut, _guard.Ask().Step);
    }

    [Fact]
    public void Saying_again_that_nobody_controls_does_not_begin_the_time_anew()
    {
        _guard.SetControlled(false);
        Assert.Equal(GuardStep.CountDown, _guard.Ask().Step);

        _guard.SetControlled(true);
        _guard.SetControlled(false);
        _clock.Advance(59);
        _guard.SetControlled(false);
        _clock.Advance(1);
        Assert.Equal(GuardStep.CountDown, _guard.Ask().Step);
    }

    [Fact]
    public void Typing_is_discarded_during_control_and_for_a_second_after_it()
    {
        Assert.True(_guard.TakesTyping);
        _guard.SetControlled(true);
        _clock.Advance(5);
        Assert.False(_guard.TakesTyping);
        _guard.SetControlled(false);
        _clock.Advance(0.999);
        Assert.False(_guard.TakesTyping);
        _clock.Advance(0.001);
        Assert.True(_guard.TakesTyping);
    }
}
