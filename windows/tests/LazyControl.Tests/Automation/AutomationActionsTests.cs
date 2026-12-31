using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Automation;

public sealed class AutomationActionsTests
{
    private readonly FakeMachine _machine = new();
    private readonly ConcurrentQueue<string> _shown = new();

    [Fact]
    public async Task ControlEndsBeforeThisPcLocks()
    {
        IReadOnlyList<string>? before = null;
        var actions = Create(() => before = [.. _machine.Calls]);
        actions.Start(Rule(AutomationAction.Lock), "Tab");
        await actions.Settled();
        Assert.Empty(before!);
        Assert.Equal(["lock"], _machine.Calls);
        Assert.Empty(_shown);
    }

    [Fact]
    public async Task ThisPcLocksWhenControlDoesNotEnd()
    {
        var actions = Create(() => throw new TimeoutException());
        actions.Start(Rule(AutomationAction.Lock), "Tab");
        await actions.Settled();
        Assert.Equal(["lock"], _machine.Calls);
        Assert.Equal(["auto.failed Tab"], _shown);
    }

    [Fact]
    public async Task ActionsRunInTheirOrder()
    {
        var actions = Create(() => { });
        for (var round = 0; round < 20; round++)
        {
            actions.Start(Rule(AutomationAction.Mute), "Tab");
            actions.Start(Rule(AutomationAction.Unmute), "Tab");
        }
        await actions.Settled();
        Assert.Equal(Enumerable.Repeat(new[] { "muted True", "muted False" }, 20).SelectMany(pair => pair), _machine.Calls);
    }

    private AutomationActions Create(Action endControl) => new(_machine, endControl, (text, name) => _shown.Enqueue($"{text} {name}"));

    private static AutomationRule Rule(AutomationAction action) => new(1, AutomationEvent.Leaves, null, action);
}
