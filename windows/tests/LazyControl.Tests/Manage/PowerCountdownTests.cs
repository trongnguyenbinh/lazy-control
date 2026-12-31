using System.Collections.Concurrent;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class PowerCountdownTests : IDisposable
{
    private const string Desk = "pc:desk";
    private const string Tablet = "pc:tablet";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly FakeMachine _machine = new();
    private readonly ManualClock _clock = new();
    private readonly ManagedPc _managed;
    private readonly List<(string Address, string Json)> _replies = [];
    private readonly List<string> _states = [];

    public PowerCountdownTests()
    {
        _machine.Status = _machine.Status with { CanSleep = true };
        _profiles = _folder.Profiles();
        foreach (var (address, name) in new[] { (Desk, "Desk"), (Tablet, "Tablet") })
            _profiles.Save(new DeviceProfile(address, name) { Approved = true, ManagesThisPc = true });
        _managed = new(_port, _profiles, _machine, _clock)
        {
            ReleaseTarget = () => _machine.Calls.Enqueue("target released"),
            ReleaseControl = () => _machine.Calls.Enqueue("released")
        };
        _managed.SetOn(true);
        _port.Connect(Tablet, 3);
        _port.Connect(Desk, 3);
    }

    public void Dispose()
    {
        _managed.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [InlineData("restart", CountdownKind.Restart, "end Restart")]
    [InlineData("shutDown", CountdownKind.ShutDown, "end ShutDown")]
    public async Task AfterThirtySecondsEndingIsSentAndWindowsEndsOnce(string action, CountdownKind kind, string call)
    {
        await StartAsync(action);
        Assert.Equal(new CountdownInfo(kind, "Desk", 30), _managed.Countdown);
        Assert.Equal([true], _port.Controls);
        await StateAsync($"\"countdown\":\"{action}\"");
        _clock.Advance(29.9);
        Assert.Equal(new CountdownInfo(kind, "Desk", 1), _managed.Countdown);
        await Task.Delay(50);
        Assert.Equal(["target released"], _machine.Calls);
        Assert.Equal([true], _port.Controls);

        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = _ => held.Task;
        _clock.Advance(0.1);
        await Task.Delay(50);
        Assert.Equal(["target released"], _machine.Calls);
        held.SetResult();
        await ReplyAsync(Desk, 1, "ending");
        await Limits.Until(() => _machine.Calls.Contains(call));
        Assert.Equal(["target released", "released", call], _machine.Calls);
        Assert.Equal([true, false], _port.Controls);
        Assert.Null(_managed.Countdown);
        _clock.Advance(60);
        await Task.Delay(50);
        Assert.Equal(3, _machine.Calls.Count);
    }

    [Fact]
    public async Task TellsTheSecondsLeftEverySecond()
    {
        var seen = new ConcurrentQueue<int?>();
        await StartAsync("restart");
        await Task.Delay(50);
        _managed.Changed += () => seen.Enqueue(_managed.Countdown?.SecondsLeft);
        foreach (var expected in new[] { 29, 28, 27 })
        {
            _clock.Advance(1);
            await Limits.Until(() => seen.Contains(expected));
        }
        Assert.Equal([29, 28, 27], seen);
    }

    [Theory]
    [InlineData("local")]
    [InlineData("permission")]
    [InlineData("switch")]
    [InlineData("sleep")]
    public async Task TheCountdownStopsAndTellsThePcThatStartedIt(string reason)
    {
        await StartAsync("shutDown");
        switch (reason)
        {
            case "local": _managed.CancelCountdown(); break;
            case "permission": _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false)); break;
            case "switch": _managed.SetOn(false); break;
            case "sleep": await SendAsync(Tablet, 9, "sleep", "accepted"); break;
        }
        await ReplyAsync(Desk, 1, "cancelled");
        await StaysOnAsync();
        Assert.Equal([true, false], _port.Controls);
    }

    [Theory]
    [InlineData("disconnect")]
    [InlineData("reconnect")]
    [InlineData("exit")]
    public async Task TheCountdownStopsWith(string reason)
    {
        await StartAsync("shutDown");
        var controls = _port.Controls;
        switch (reason)
        {
            case "disconnect": _port.Disconnect(Desk); break;
            case "reconnect": _port.Connect(Desk, 3); break;
            case "exit": _managed.Dispose(); break;
        }
        await StaysOnAsync();
        Assert.Equal(reason == "exit" ? [true, false] : [true], controls);
        if (reason == "reconnect") Assert.Empty(_port.Controls);
    }

    [Fact]
    public async Task OnlyThePcThatStartedItMayCancel()
    {
        await StartAsync("restart");
        await SendAsync(Tablet, 1, "cancel", "refused", "notAllowed");
        await SendAsync(Tablet, 2, "shutDown", "refused", "busy");
        await SendAsync(Desk, 2, "restart", "refused", "busy");
        Assert.Equal(CountdownKind.Restart, _managed.Countdown!.Kind);
        Assert.Equal([true], _port.Controls);
        await SendAsync(Desk, 3, "cancel", "accepted");
        await ReplyAsync(Desk, 1, "cancelled");
        await StaysOnAsync();
        Assert.Equal([true, false], _port.Controls);
        await SendAsync(Desk, 4, "cancel", "refused", "unavailable");
        await SendAsync(Tablet, 3, "restart", "accepted");
        Assert.Equal("Tablet", _managed.Countdown!.PcName);
    }

    [Fact]
    public async Task ACountdownWhoseAcceptedCannotBeSentDoesNotRun()
    {
        await StateAsync("\"canSleep\":true");
        _port.BeforeSend = _ => throw new IOException("lost");
        Send(Desk, 1, "restart");
        await Limits.Until(() => _port.Controls.Count == 2);
        _port.BeforeSend = _ => Task.CompletedTask;
        await StaysOnAsync();
        Assert.Equal([true, false], _port.Controls);
    }

    [Fact]
    public async Task WithoutEndingThePcStaysOn()
    {
        await StartAsync("shutDown");
        await Task.Delay(50);
        _port.BeforeSend = _ => throw new IOException("lost");
        _clock.Advance(30);
        await Limits.Until(() => _managed.Countdown is null);
        await StaysOnAsync();
    }

    [Theory]
    [InlineData("local")]
    [InlineData("exit")]
    [InlineData("permission")]
    public async Task StoppingInTheLastMomentStillKeepsThePcOn(string reason)
    {
        await StartAsync("shutDown");
        using var release = new ManualResetEventSlim();
        using var isReleasing = new ManualResetEventSlim();
        _managed.ReleaseControl = () =>
        {
            isReleasing.Set();
            release.Wait(Limits.Wait);
        };
        _clock.Advance(30);
        Assert.True(await Task.Run(() => isReleasing.Wait(Limits.Wait)));
        switch (reason)
        {
            case "local": _managed.CancelCountdown(); break;
            case "exit": _managed.Dispose(); break;
            case "permission": _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false)); break;
        }
        release.Set();
        await StaysOnAsync();
        if (reason != "exit") await ReplyAsync(Desk, 1, "failed", "stopped");
        Assert.Equal([true, false], _port.Controls);
    }

    [Fact]
    public async Task WhenControlDoesNotEndThePcStaysOn()
    {
        await StartAsync("restart");
        _managed.ReleaseControl = () => throw new InvalidOperationException("stuck");
        _clock.Advance(30);
        await ReplyAsync(Desk, 1, "failed", "error");
        await StaysOnAsync();
    }

    [Fact]
    public async Task WhenItsOwnControlDoesNotEndTheCountdownFails()
    {
        _managed.ReleaseTarget = () => throw new InvalidOperationException("stuck");
        Send(Desk, 1, "restart");
        await ReplyAsync(Desk, 1, "failed", "error");
        await StaysOnAsync();
        Assert.Equal([true, false], _port.Controls);
    }

    [Fact]
    public async Task AnErrorOfWindowsIsReported()
    {
        await StartAsync("restart");
        _machine.Failure = new InvalidOperationException("no");
        _clock.Advance(30);
        await ReplyAsync(Desk, 1, "failed", "error");
        _machine.Failure = null;
        _managed.WindowsStays();
        await SendAsync(Desk, 2, "restart", "accepted");
        Assert.DoesNotContain(_replies, reply => reply.Json.Contains("stopped"));
    }

    [Fact]
    public async Task WhenWindowsStaysTheReplyIsStoppedOnce()
    {
        _managed.WindowsStays();
        await StartAsync("restart");
        _managed.WindowsStays();
        Assert.NotNull(_managed.Countdown);
        _clock.Advance(30);
        await Limits.Until(() => _machine.Calls.Contains("end Restart"));
        _managed.WindowsStays();
        _managed.WindowsStays();
        await ReplyAsync(Desk, 1, "failed", "stopped");
        await SendAsync(Desk, 2, "shutDown", "accepted");
        Assert.Single(_replies, reply => reply.Json.Contains("stopped"));
    }

    [Fact]
    public async Task CancellingWhileWindowsAlreadyEndsSendsNoResult()
    {
        await StartAsync("restart");
        using var isEnding = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        _machine.BeforeCall = () =>
        {
            isEnding.Set();
            finish.Wait(Limits.Wait);
        };
        _clock.Advance(30);
        Assert.True(await Task.Run(() => isEnding.Wait(Limits.Wait)));
        _managed.CancelCountdown();
        finish.Set();
        await Limits.Until(() => _machine.Calls.Contains("end Restart"));
        await SendAsync(Tablet, 1, "cancel", "refused", "unavailable");
        Assert.DoesNotContain(_replies, reply => reply.Json.Contains("failed"));
        _managed.WindowsStays();
        await ReplyAsync(Desk, 1, "failed", "stopped");
    }

    [Fact]
    public async Task ARingThatWasAcceptedBeforeSleepDoesNotSound()
    {
        await StateAsync("\"canSleep\":true");
        await StateAsync("\"canSleep\":true");
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = _ =>
        {
            isHeld.TrySetResult();
            return held.Task;
        };
        Send(Tablet, 1, "ring");
        await isHeld.Task.WaitAsync(Limits.Wait);
        _port.BeforeSend = _ => Task.CompletedTask;
        using var isReleasing = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _managed.ReleaseControl = () =>
        {
            isReleasing.Set();
            release.Wait(Limits.Wait);
        };
        await SendAsync(Desk, 1, "sleep", "accepted");
        Assert.True(await Task.Run(() => isReleasing.Wait(Limits.Wait)));
        held.SetResult();
        await ReplyAsync(Tablet, 1, "failed", "error");
        release.Set();
        await Limits.Until(() => _machine.Calls.Contains("sleep"));
        Assert.Equal(["sleep"], _machine.Calls);
    }

    [Fact]
    public async Task WithoutAWordOfWindowsANewCountdownCanStart()
    {
        await StartAsync("restart");
        _clock.Advance(30);
        await Limits.Until(() => _machine.Calls.Contains("end Restart"));
        await SendAsync(Desk, 2, "shutDown", "accepted");
        await Limits.Until(() => _machine.Calls.Count(call => call == "target released") == 2);
        _clock.Advance(30);
        await Limits.Until(() => _machine.Calls.Contains("end ShutDown"));
    }

    [Fact]
    public async Task AGapAsAfterSleepStopsTheCountdown()
    {
        await StartAsync("shutDown");
        await Task.Delay(50);
        _clock.Jump(31);
        await ReplyAsync(Desk, 1, "cancelled");
        await StaysOnAsync();
    }

    [Fact]
    public async Task RingingEndsBeforeWindows()
    {
        await StartAsync("restart");
        _clock.Advance(15);
        await SendAsync(Desk, 2, "ring", "accepted");
        await Limits.Until(() => _machine.Calls.Contains("tone"));
        _clock.Advance(15);
        await Limits.Until(() => _machine.Calls.Contains("end Restart"));
        Assert.Equal(["target released", "volume 50", "tone", "silence", "volume 45", "released", "end Restart"], _machine.Calls);
    }

    [Fact]
    public async Task AnEmptyListOfAdaptersKeepsTheLastOne()
    {
        await StateAsync("\"wake\":[\"0a1b2c3d4e5f\"]");
        _machine.Status = _machine.Status with { Wake = [], Volume = 46 };
        _clock.Advance(1);
        await StateAsync("\"volume\":46", "\"wake\":[\"0a1b2c3d4e5f\"]");
        _managed.SetOn(false);
        _managed.SetOn(true);
        await StateAsync("\"allowed\":true", "\"wake\":[\"0a1b2c3d4e5f\"]");
        _machine.Status = _machine.Status with { Wake = ["0a1b2c3d4e60"] };
        _clock.Advance(1);
        await StateAsync("\"wake\":[\"0a1b2c3d4e60\"]");
    }

    [Fact]
    public async Task ACancelDoesNotWaitForALockThatHangs()
    {
        await StartAsync("restart");
        _clock.Advance(28);
        using var held = HoldReleaseControl();
        await SendAsync(Desk, 2, "lock", "accepted");
        await held.Reached();
        _clock.Advance(1);
        Send(Desk, 3, "cancel");
        Assert.Null(_managed.Countdown);
        await ReplyAsync(Desk, 1, "cancelled");
        Assert.Equal([(2, "accepted"), (3, "accepted"), (1, "cancelled")], Order(Desk)[1..]);
        _clock.Advance(5);
        held.Release();
        await StaysOnAsync();
        Assert.Equal([true, false], _port.Controls);
    }

    [Fact]
    public async Task ACancelDoesNotWaitForABusyMachine()
    {
        await StartAsync("restart");
        using var isReading = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        _machine.BeforeReadEnds = () =>
        {
            isReading.Set();
            finish.Wait(Limits.Wait);
        };
        _clock.Advance(1);
        Assert.True(await Task.Run(() => isReading.Wait(Limits.Wait)));
        await SendAsync(Desk, 2, "mute", "accepted");
        Send(Desk, 3, "cancel");
        Assert.Null(_managed.Countdown);
        await ReplyAsync(Desk, 1, "cancelled");
        finish.Set();
        await StaysOnAsync();
    }

    [Fact]
    public async Task ACancelCountsAfterTwentyCommandsInTheSameSecond()
    {
        await StartAsync("shutDown");
        for (var request = 2; request <= 21; request++) Send(Desk, request, "mute");
        await ReplyAsync(Desk, 21, "refused", "busy");
        Send(Desk, 22, "cancel");
        Assert.Null(_managed.Countdown);
        await ReplyAsync(Desk, 22, "accepted");
        await ReplyAsync(Desk, 1, "cancelled");
        await StaysOnAsync();
    }

    [Fact]
    public async Task ACancelAlsoStopsARestartThatStillWaits()
    {
        using var held = HoldReleaseControl();
        await SendAsync(Desk, 1, "lock", "accepted");
        await held.Reached();
        Send(Desk, 2, "restart");
        Send(Desk, 3, "cancel");
        await ReplyAsync(Desk, 2, "cancelled");
        Send(Desk, 4, "cancel");
        await ReplyAsync(Desk, 4, "refused", "unavailable");
        held.Release();
        await Limits.Until(() => _machine.Calls.Contains("lock"));
        await SendAsync(Desk, 5, "mute", "accepted");
        Assert.Equal([(1, "accepted"), (2, "accepted"), (3, "accepted"), (2, "cancelled"), (4, "refused"), (5, "accepted")], Order(Desk));
        await StaysOnAsync();
        Assert.Empty(_port.Controls);
        Assert.DoesNotContain("target released", _machine.Calls);
    }

    [Fact]
    public async Task ManyCancelsRightAfterARestartNeverLeaveItRunning()
    {
        for (var round = 0; round < 200; round++)
        {
            var request = round * 2 + 1;
            Send(Desk, request, "restart");
            if (round % 2 == 0) await Task.Yield();
            Send(Desk, request + 1, "cancel");
            await ReplyAsync(Desk, request, "cancelled");
            await SendAsync(Desk, request, "stopRing", "accepted");
            Assert.Null(_managed.Countdown);
            Assert.Equal([(request, "accepted"), (request + 1, "accepted"), (request, "cancelled")], Order(Desk)[..3]);
            _replies.Clear();
            await SendAsync(Desk, 1000 + round, "stopRing", "accepted");
            _replies.Clear();
            _clock.Advance(1);
        }
    }

    [Fact]
    public async Task AFloodOfCancelsStaysBounded()
    {
        await StartAsync("restart");
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = _ => held.Task;
        for (var request = 2; request <= 5000; request++) Send(Desk, request, "cancel");
        Assert.Null(_managed.Countdown);
        _port.BeforeSend = _ => Task.CompletedTask;
        held.SetResult();
        await Task.Delay(300);
        Assert.InRange(_port.CountSent(), 2, 80);
        _clock.Advance(1);
        await SendAsync(Desk, 5001, "cancel", "refused", "unavailable");
    }

    [Fact]
    public async Task AfterASleepBetweenEndingAndTheEndThePcStaysOn()
    {
        await StartAsync("shutDown");
        using var held = HoldReleaseControl();
        _clock.Advance(30);
        await held.Reached();
        _clock.Jump(60);
        held.Release();
        await ReplyAsync(Desk, 1, "failed", "stopped");
        await StaysOnAsync();
        Assert.Equal([true, false], _port.Controls);
    }

    [Fact]
    public async Task AShortDelayAfterEndingStillEndsWindows()
    {
        await StartAsync("shutDown");
        using var held = HoldReleaseControl();
        _clock.Advance(30);
        await held.Reached();
        _clock.Jump(4.9);
        held.Release();
        await Limits.Until(() => _machine.Calls.Contains("end ShutDown"));
    }

    [Fact]
    public async Task AReleaseOfControlThatTakesSixSecondsKeepsThePcOn()
    {
        await StartAsync("restart");
        using var held = HoldReleaseControl();
        _clock.Advance(30);
        await held.Reached();
        _clock.Advance(6);
        held.Release();
        await ReplyAsync(Desk, 1, "failed", "stopped");
        await StaysOnAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancelIsRefusedWhenOnlyTheNextRestartCanBeStopped(bool isWindowsEnding)
    {
        await StartAsync("restart");
        using var held = new Held();
        if (isWindowsEnding) _machine.BeforeCall = held.Wait;
        else _managed.ReleaseControl = held.Wait;
        _clock.Advance(30);
        await held.Reached();
        await SendAsync(Desk, 2, isWindowsEnding ? "mute" : "lock", "accepted");
        Send(Desk, 3, "shutDown");
        Send(Desk, 4, "cancel");
        await ReplyAsync(Desk, 3, "cancelled");
        await ReplyAsync(Desk, 4, "refused", "unavailable");
        held.Release();
        await Limits.Until(() => _machine.Calls.Contains("end Restart"));
        await SendAsync(Desk, 5, "stopRing", "accepted");
        Assert.Equal([(1, "accepted"), (1, "ending"), (2, "accepted"), (3, "accepted"), (4, "refused"), (3, "cancelled"), (5, "accepted")], Order(Desk));
        Assert.DoesNotContain("end ShutDown", _machine.Calls);
        Assert.Null(_managed.Countdown);
    }

    private Held HoldReleaseControl()
    {
        var held = new Held();
        _managed.ReleaseControl = held.Wait;
        return held;
    }

    private List<(int Request, string Result)> Order(string address) => _replies.Where(reply => reply.Address == address)
        .Select(reply => System.Text.Json.JsonDocument.Parse(reply.Json).RootElement)
        .Select(reply => (reply.GetProperty("request").GetInt32(), reply.GetProperty("result").GetString()!)).ToList();

    private sealed class Held : IDisposable
    {
        private readonly ManualResetEventSlim _reached = new();
        private readonly ManualResetEventSlim _release = new();

        public void Wait()
        {
            _reached.Set();
            _release.Wait(Limits.Wait);
        }

        public async Task Reached() => Assert.True(await Task.Run(() => _reached.Wait(Limits.Wait)));

        public void Release() => _release.Set();

        public void Dispose() => Release();
    }

    private async Task StartAsync(string action)
    {
        await SendAsync(Desk, 1, action, "accepted");
        await Limits.Until(() => _machine.Calls.Contains("target released"));
    }

    private async Task StaysOnAsync()
    {
        await Limits.Until(() => _managed.Countdown is null);
        _clock.Advance(60);
        await Task.Delay(50);
        Assert.DoesNotContain(_machine.Calls, call => call.StartsWith("end"));
    }

    private void Send(string address, int request, string action) =>
        _port.Receive(address, PcMessageType.Manage, $$"""{"request":{{request}},"action":"{{action}}"}""");

    private Task SendAsync(string address, int request, string action, string result, string? reason = null)
    {
        Send(address, request, action);
        return ReplyAsync(address, request, result, reason);
    }

    private async Task ReplyAsync(string address, int request, string result, string? reason = null)
    {
        var end = reason is null ? "" : $",\"reason\":\"{reason}\"";
        var expected = (address, $"{{\"request\":{request},\"result\":\"{result}\"{end}}}");
        while (!_replies.Contains(expected)) await ReadAsync();
    }

    private async Task StateAsync(params string[] parts)
    {
        while (!_states.Any(state => parts.All(state.Contains))) await ReadAsync();
        _states.Clear();
    }

    private async Task ReadAsync()
    {
        var (address, type, json) = await _port.NextAsync();
        if (type == PcMessageType.ManageReply) _replies.Add((address, json));
        else _states.Add(json);
    }
}
