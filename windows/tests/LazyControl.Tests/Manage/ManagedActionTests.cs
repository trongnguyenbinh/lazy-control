using System.Collections.Concurrent;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class ManagedActionTests : IDisposable
{
    private const string Desk = "pc:desk";
    private const string Tablet = "pc:tablet";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly FakeMachine _machine = new();
    private readonly ManualClock _clock = new();
    private readonly ManagedPc _managed;
    private readonly ConcurrentQueue<(string Address, string Json)> _replies = [];

    public ManagedActionTests()
    {
        _machine.Status = _machine.Status with { Volume = 20, Muted = true, CanSleep = true };
        _profiles = _folder.Profiles();
        foreach (var (address, name) in new[] { (Desk, "Desk"), (Tablet, "Tablet") })
            _profiles.Save(new DeviceProfile(address, name) { Approved = true, ManagesThisPc = true });
        _managed = new(_port, _profiles, _machine, _clock) { ReleaseControl = () => _machine.Calls.Enqueue("released") };
        _managed.SetOn(true);
        _port.Connect(Desk, 3);
        _port.Connect(Tablet, 3);
    }

    public void Dispose()
    {
        _managed.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task RingsAtHalfVolumeAndPutsBothValuesBackAfter30Seconds()
    {
        var changes = 0;
        _managed.Changed += () => Interlocked.Increment(ref changes);
        await RingAsync();
        Assert.Equal(["muted False", "volume 50", "tone"], _machine.Calls);
        await Limits.Until(() => Volatile.Read(ref changes) == 1);
        await StateAsync("\"volume\":50,\"muted\":false", "\"ringing\":true");
        _clock.Advance(29.9);
        Assert.Equal("Desk", _managed.RingingFor);
        _clock.Advance(0.1);
        Assert.Null(_managed.RingingFor);
        Assert.Equal(2, Volatile.Read(ref changes));
        Assert.Equal(["muted False", "volume 50", "tone", "silence", "volume 20", "muted True"], _machine.Calls);
        await StateAsync("\"volume\":20,\"muted\":true", "\"ringing\":false");
    }

    [Fact]
    public async Task LeavesALouderOutputAsItIs()
    {
        _machine.Status = _machine.Status with { Volume = 80, Muted = false };
        await RingAsync();
        _managed.StopRinging();
        Assert.Equal(["tone", "silence"], _machine.Calls);
    }

    [Fact]
    public async Task AValueThatTheUserChangedMeanwhileStays()
    {
        await RingAsync();
        _machine.Status = _machine.Status with { Volume = 35 };
        _managed.StopRinging();
        Assert.Equal((35, true), (_machine.Status.Volume, _machine.Status.Muted));
    }

    [Fact]
    public async Task ValuesThatAnotherPcSetsMeanwhileStay()
    {
        await RingAsync();
        await SendAsync(Tablet, 1, "volume\",\"value\":50,\"x\":\"", "accepted");
        await SendAsync(Tablet, 2, "unmute", "accepted");
        await Limits.Until(() => _machine.Calls.Count == 5);
        _managed.StopRinging();
        Assert.Equal((50, false), (_machine.Status.Volume, _machine.Status.Muted));
    }

    [Fact]
    public async Task AChangedDefaultOutputKeepsItsValuesAndTheEarlierOneGetsItsBack()
    {
        await RingAsync();
        _machine.ChangeOutput("headphones", 50, false);
        _managed.StopRinging();
        Assert.Equal((50, false), (_machine.Status.Volume, _machine.Status.Muted));
        Assert.Equal(new MachineOutput("speakers", 20, true), _machine.Others["speakers"]);
    }

    [Fact]
    public async Task ACommandForAnotherOutputDoesNotKeepTheValuesOfTheFirstOne()
    {
        await RingAsync();
        _machine.ChangeOutput("headphones", 60, false);
        await SendAsync(Tablet, 1, "volume\",\"value\":70,\"x\":\"", "accepted");
        await SendAsync(Tablet, 2, "unmute", "accepted");
        await Limits.Until(() => _machine.Calls.Count == 5);
        _managed.StopRinging();
        Assert.Equal((70, false), (_machine.Status.Volume, _machine.Status.Muted));
        Assert.Equal(new MachineOutput("speakers", 20, true), _machine.Others["speakers"]);
    }

    [Fact]
    public async Task AnOutputThatGoesAwayBeforeTheCallIsUnavailable()
    {
        _machine.BeforeCall = () =>
        {
            _machine.Status = _machine.Status with { Volume = null, Muted = null };
            throw new InvalidOperationException("gone");
        };
        await SendAsync(Desk, 1, "mute", "accepted");
        await ReplyAsync(Desk, 1, "failed\",\"reason\":\"unavailable");
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public async Task AFaultyListenerDoesNotChangeTheResultOfRinging()
    {
        _managed.Changed += () => throw new NotSupportedException("broken");
        await RingAsync();
        await SendAsync(Desk, 2, "stopRing", "accepted");
        await Limits.Until(() => _machine.Status is { Volume: 20, Muted: true });
        await SendAsync(Desk, 3, "unmute", "accepted");
        Assert.DoesNotContain(_replies, reply => reply.Json.Contains("failed"));
    }

    [Fact]
    public async Task AnOutputThatIsGoneCausesNoError()
    {
        await RingAsync();
        _machine.Status = _machine.Status with { Volume = null, Muted = null };
        _managed.StopRinging();
        Assert.Null(_managed.RingingFor);
        Assert.Equal("silence", _machine.Calls.Last());
        await SendAsync(Desk, 2, "stopRing", "accepted");
    }

    [Fact]
    public async Task RingingNeedsAnOutput()
    {
        _machine.Status = _machine.Status with { Volume = null, Muted = null };
        _clock.Advance(1);
        await StateAsync("\"charging\":true,\"canSleep\"");
        await SendAsync(Desk, 1, "ring", "refused\",\"reason\":\"unavailable");
        Assert.Null(_managed.RingingFor);
    }

    [Fact]
    public async Task AToneThatFailsLeavesNothingBehind()
    {
        _machine.BeforeCall = () =>
        {
            if (_machine.Calls.Count == 2) throw new InvalidOperationException("no tone");
        };
        await SendAsync(Desk, 1, "ring", "accepted");
        await ReplyAsync(Desk, 1, "failed\",\"reason\":\"error");
        Assert.Null(_managed.RingingFor);
        Assert.Equal((20, true), (_machine.Status.Volume, _machine.Status.Muted));
    }

    [Theory]
    [InlineData("disconnect")]
    [InlineData("reconnect")]
    [InlineData("permission")]
    [InlineData("removed")]
    [InlineData("switch")]
    [InlineData("stopRing")]
    [InlineData("exit")]
    public async Task RingingEndsWith(string reason)
    {
        await RingAsync();
        switch (reason)
        {
            case "disconnect": _port.Disconnect(Desk); break;
            case "reconnect": _port.Connect(Desk, 3); break;
            case "permission": _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false)); break;
            case "removed": _profiles.Update(Desk, saved => saved!.Revoked()); break;
            case "switch": _managed.SetOn(false); break;
            case "stopRing": await SendAsync(Tablet, 1, "stopRing", "accepted"); break;
            case "exit":
                _managed.Dispose();
                Assert.Equal((20, true), (_machine.Status.Volume, _machine.Status.Muted));
                break;
        }
        await Limits.Until(() => _machine.Status is { Volume: 20, Muted: true });
        Assert.Null(_managed.RingingFor);
        Assert.Contains("silence", _machine.Calls);
    }

    [Fact]
    public async Task ASecondRingDoesNotTakeOver()
    {
        await RingAsync();
        _clock.Advance(20);
        await SendAsync(Tablet, 1, "ring", "accepted");
        Assert.Equal("Desk", _managed.RingingFor);
        _port.Disconnect(Tablet);
        await Task.Delay(50);
        Assert.Equal("Desk", _managed.RingingFor);
        _clock.Advance(10);
        Assert.Null(_managed.RingingFor);
        Assert.Single(_machine.Calls, "tone");
    }

    [Fact]
    public async Task RingingEndsWithTheFirstPcAlthoughASecondOneAsked()
    {
        await RingAsync();
        await SendAsync(Tablet, 1, "ring", "accepted");
        _port.Disconnect(Desk);
        await Limits.Until(() => _machine.Status is { Volume: 20, Muted: true });
        Assert.Null(_managed.RingingFor);
    }

    [Fact]
    public async Task RingingAgainRightAfterTheEndPutsTheFirstValuesBack()
    {
        await RingAsync();
        _managed.StopRinging();
        await SendAsync(Tablet, 1, "ring", "accepted");
        await Limits.Until(() => _machine.Calls.Count(call => call == "tone") == 2);
        Assert.Equal("Tablet", _managed.RingingFor);
        _clock.Advance(30);
        Assert.Equal((20, true), (_machine.Status.Volume, _machine.Status.Muted));
    }

    [Fact]
    public async Task ControlEndsBeforeThePcIsLocked()
    {
        await SendAsync(Desk, 1, "lock", "accepted");
        await Limits.Until(() => _machine.Calls.Count == 2);
        Assert.Equal(["released", "lock"], _machine.Calls);
        _managed.SetLocked(true);
        _clock.Advance(10);
        await Task.Delay(50);
        await SendAsync(Desk, 2, "lock", "accepted");
        await SendAsync(Desk, 3, "stopRing", "accepted");
        Assert.Equal(["released", "lock"], _machine.Calls);
        Assert.DoesNotContain(_replies, reply => reply.Json.Contains("failed"));
    }

    [Fact]
    public async Task WithoutTheLockEventTheCommandFailsAfter3Seconds()
    {
        await SendAsync(Desk, 1, "lock", "accepted");
        await Limits.Until(() => _machine.Calls.Contains("lock"));
        await SendAsync(Desk, 2, "stopRing", "accepted");
        _clock.Advance(2.9);
        await Task.Delay(50);
        Assert.DoesNotContain(_replies, reply => reply.Json.Contains("failed"));
        _clock.Advance(0.1);
        await ReplyAsync(Desk, 1, "failed\",\"reason\":\"error");
    }

    [Fact]
    public async Task AfterUnlockingThePcCanBeLockedAgain()
    {
        _managed.SetLocked(true);
        _managed.SetLocked(false);
        await SendAsync(Desk, 1, "lock", "accepted");
        await Limits.Until(() => _machine.Calls.Contains("lock"));
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("sleep")]
    public async Task WithoutTheEndOfControlNothingIsCalled(string action)
    {
        _managed.ReleaseControl = () => throw new InvalidOperationException("stuck");
        await SendAsync(Desk, 1, action, "accepted");
        await ReplyAsync(Desk, 1, "failed\",\"reason\":\"error");
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public async Task AcceptedLeavesAndControlAndRingingEndBeforeThePcSleeps()
    {
        await RingAsync();
        _machine.Calls.Clear();
        using var awake = new ManualResetEventSlim();
        _machine.BeforeCall = () =>
        {
            if (_machine.Status is { Volume: 20, Muted: true }) awake.Wait(Limits.Wait);
        };
        try
        {
            await SendAsync(Desk, 2, "sleep", "accepted");
            await Limits.Until(() => _machine.Calls.Contains("released"));
            Assert.Null(_managed.RingingFor);
            Assert.Equal(["silence", "volume 20", "muted True", "released"], _machine.Calls);
            await SendAsync(Desk, 3, "sleep", "refused\",\"reason\":\"busy");
            await SendAsync(Desk, 4, "ring", "refused\",\"reason\":\"busy");
            _managed.StopRinging();
        }
        finally
        {
            awake.Set();
        }
        await Limits.Until(() => _machine.Calls.Contains("sleep"));
        await Task.Delay(50);
        Assert.Single(_machine.Calls, "sleep");
    }

    [Fact]
    public async Task RefusesToSleepWhenWindowsCannot()
    {
        _machine.Status = _machine.Status with { CanSleep = false };
        _clock.Advance(1);
        await StateAsync("\"canSleep\":false");
        await SendAsync(Desk, 1, "sleep", "refused\",\"reason\":\"unavailable");
        Assert.Empty(_machine.Calls);
    }

    private async Task RingAsync()
    {
        await SendAsync(Desk, 1, "ring", "accepted");
        await Limits.Until(() => _machine.Calls.Contains("tone"));
        Assert.Equal("Desk", _managed.RingingFor);
    }

    private async Task SendAsync(string address, int request, string action, string result)
    {
        _port.Receive(address, PcMessageType.Manage, $$"""{"request":{{request}},"action":"{{action}}"}""");
        await ReplyAsync(address, request, result);
    }

    private async Task ReplyAsync(string address, int request, string result)
    {
        var expected = (address, $$"""{"request":{{request}},"result":"{{result}}"}""");
        while (!_replies.Contains(expected))
        {
            var (from, type, json) = await _port.NextAsync();
            if (type == PcMessageType.ManageReply) _replies.Enqueue((from, json));
        }
    }

    private async Task StateAsync(params string[] parts)
    {
        while (true)
        {
            var (_, type, json) = await _port.NextAsync();
            if (type == PcMessageType.ManageReply) _replies.Enqueue(("", json));
            else if (parts.All(json.Contains)) return;
        }
    }
}
