using System.Runtime.InteropServices;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class ManagedPcTests : IDisposable
{
    private const string Desk = "pc:desk";
    private const string Tablet = "pc:tablet";
    private const string Denied = """{"allowed":false}""";
    private const string Usual =
        """{"allowed":true,"battery":72,"charging":true,"volume":45,"muted":false,"canSleep":false,"locked":false,"ringing":false,"wake":["0a1b2c3d4e5f"]}""";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly FakeMachine _machine = new();
    private readonly ManualClock _clock = new();
    private readonly ManagedPc _managed;

    public ManagedPcTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ManagesThisPc = true });
        _profiles.Save(new DeviceProfile(Tablet, "Tablet") { Approved = true });
        _managed = new(_port, _profiles, _machine, _clock);
    }

    public void Dispose()
    {
        _managed.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task SendsTheStateAtTheStart()
    {
        await ConnectAsync();
    }

    [Fact]
    public async Task WithoutTheSwitchNobodyMayManage()
    {
        _port.Connect(Desk, 3);
        Assert.Equal((Desk, PcMessageType.ManageState, Denied), await _port.NextAsync());
        Assert.Equal("""{"request":1,"result":"refused","reason":"notAllowed"}""", await AnswerAsync("""{"request":1,"action":"mute"}"""));
        Assert.Empty(_machine.Calls);
        Assert.Equal(0, _machine.Reads);
    }

    [Fact]
    public async Task WithoutPermissionTheStateIsNotAllowedAndEachCommandRefused()
    {
        _managed.SetOn(true);
        _port.Connect(Tablet, 3);
        Assert.Equal((Tablet, PcMessageType.ManageState, Denied), await _port.NextAsync());
        var request = 0;
        foreach (var action in new[] { "volume\",\"value\":\"", "mute", "unmute", "ring", "stopRing", "lock", "sleep", "restart", "shutDown", "cancel", "dance" })
        {
            request++;
            var json = action.StartsWith("volume") ? $$"""{"request":{{request}},"action":"volume","value":10}""" : $$"""{"request":{{request}},"action":"{{action}}"}""";
            _port.Receive(Tablet, PcMessageType.Manage, json);
            Assert.Equal($$"""{"request":{{request}},"result":"refused","reason":"notAllowed"}""", await _port.NextJsonAsync());
        }
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public async Task TakingThePermissionAwaySendsNotAllowedAtOnce()
    {
        await ConnectAsync();
        _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false));
        Assert.Equal(Denied, await _port.NextJsonAsync());
        Assert.Equal("""{"request":1,"result":"refused","reason":"notAllowed"}""", await AnswerAsync("""{"request":1,"action":"mute"}"""));
        _profiles.Update(Desk, saved => saved!.WithManagesThisPc(true));
        Assert.Equal(Usual, await _port.NextJsonAsync());
    }

    [Fact]
    public async Task TheSwitchChangesTheState()
    {
        await ConnectAsync();
        _managed.SetOn(false);
        Assert.False(_managed.IsOn);
        Assert.Equal(Denied, await _port.NextJsonAsync());
        _machine.Status = _machine.Status with { Volume = 10 };
        _managed.SetOn(true);
        Assert.Contains("\"volume\":10", await _port.NextJsonAsync());
    }

    [Fact]
    public async Task AnotherChangeOfTheProfileSendsNothing()
    {
        await ConnectAsync();
        _profiles.Update(Desk, saved => saved!.WithSpeed(2));
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task ReadsOnceASecondAndSendsOnlyChanges()
    {
        await ConnectAsync();
        var reads = _machine.Reads;
        _clock.Advance(0.9);
        await _port.StaysSilentAsync();
        Assert.Equal(reads, _machine.Reads);
        _clock.Advance(0.1);
        await Limits.Until(() => _machine.Reads == reads + 1);
        await _port.StaysSilentAsync();
        _machine.Status = _machine.Status with { Muted = true };
        _clock.Advance(1);
        Assert.Contains("\"muted\":true", await _port.NextJsonAsync());
    }

    [Fact]
    public async Task ReadsNothingWhileNobodyWhoMayManageIsConnected()
    {
        await ConnectAsync();
        _port.Connect(Tablet, 3);
        Assert.Equal((Tablet, PcMessageType.ManageState, Denied), await _port.NextAsync());
        _port.Disconnect(Desk);
        await Task.Delay(50);
        var reads = _machine.Reads;
        _clock.Advance(10);
        await _port.StaysSilentAsync();
        Assert.Equal(reads, _machine.Reads);
    }

    [Fact]
    public async Task AnOutputThatDisappearsLeavesTheState()
    {
        await ConnectAsync();
        _machine.Status = _machine.Status with { Volume = null, Muted = null };
        _clock.Advance(1);
        Assert.Equal("""{"allowed":true,"battery":72,"charging":true,"canSleep":false,"locked":false,"ringing":false,"wake":["0a1b2c3d4e5f"]}""",
            await _port.NextJsonAsync());
        Assert.Equal("""{"request":1,"result":"refused","reason":"unavailable"}""", await AnswerAsync("""{"request":1,"action":"volume","value":5}"""));
        Assert.Equal("""{"request":2,"result":"refused","reason":"unavailable"}""", await AnswerAsync("""{"request":2,"action":"mute"}"""));
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public async Task ChangesVolumeAndMute()
    {
        await ConnectAsync();
        Assert.Equal("""{"request":1,"result":"accepted"}""", await AnswerAsync("""{"request":1,"action":"volume","value":0}"""));
        Assert.Equal("""{"request":2,"result":"accepted"}""", await AnswerAsync("""{"request":2,"action":"mute"}"""));
        Assert.Equal("""{"request":3,"result":"accepted"}""", await AnswerAsync("""{"request":3,"action":"unmute"}"""));
        await Limits.Until(() => _machine.Calls.Count == 3);
        Assert.Equal(["volume 0", "muted True", "muted False"], _machine.Calls);
    }

    [Theory]
    [InlineData("dance")]
    [InlineData("cancel")]
    public async Task RefusesWhatItCannotDo(string action)
    {
        await ConnectAsync();
        Assert.Equal("""{"request":1,"result":"refused","reason":"unavailable"}""", await AnswerAsync($$"""{"request":1,"action":"{{action}}"}"""));
    }

    [Fact]
    public async Task RefusesThe21stCommandWithinASecond()
    {
        await ConnectAsync();
        for (var request = 1; request <= 20; request++)
            Assert.Equal($$"""{"request":{{request}},"result":"accepted"}""", await AnswerAsync($$"""{"request":{{request}},"action":"mute"}"""));
        Assert.Equal("""{"request":21,"result":"refused","reason":"busy"}""", await AnswerAsync("""{"request":21,"action":"mute"}"""));
        _clock.Advance(0.99);
        Assert.Equal("""{"request":22,"result":"refused","reason":"busy"}""", await AnswerAsync("""{"request":22,"action":"mute"}"""));
        _clock.Advance(0.01);
        Assert.Equal("""{"request":23,"result":"accepted"}""", await AnswerAsync("""{"request":23,"action":"mute"}""", skipsStates: true));
    }

    [Fact]
    public async Task AFailureOfWindowsIsReported()
    {
        await ConnectAsync();
        _machine.Failure = new COMException("broken");
        Assert.Equal("""{"request":1,"result":"accepted"}""", await AnswerAsync("""{"request":1,"action":"mute"}"""));
        Assert.Equal("""{"request":1,"result":"failed","reason":"error"}""", await _port.NextJsonAsync());
        _machine.Failure = null;
        Assert.Equal("""{"request":2,"result":"accepted"}""", await AnswerAsync("""{"request":2,"action":"mute"}"""));
        await Limits.Until(() => _machine.Calls.Count == 1);
    }

    [Fact]
    public async Task AcceptedLeavesBeforeTheCallAndTheSessionIsNotBlocked()
    {
        await ConnectAsync();
        using var release = new ManualResetEventSlim();
        _machine.BeforeCall = () => release.Wait(Limits.Wait);
        try
        {
            Assert.Equal("""{"request":1,"result":"accepted"}""", await AnswerAsync("""{"request":1,"action":"volume","value":7}"""));
            _port.Receive(Desk, PcMessageType.Manage, """{"request":2,"action":"mute"}""");
            Assert.Empty(_machine.Calls);
        }
        finally
        {
            release.Set();
        }
        Assert.Equal("""{"request":2,"result":"accepted"}""", await _port.NextJsonAsync());
    }

    [Fact]
    public async Task ACommandWhoseAnswerCannotBeSentIsNotCarriedOut()
    {
        await ConnectAsync();
        _port.BeforeSend = _ => throw new IOException("lost");
        _port.Receive(Desk, PcMessageType.Manage, """{"request":1,"action":"mute"}""");
        await Task.Delay(100);
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public async Task ThePermissionCountsAgainRightBeforeTheCall()
    {
        await ConnectAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isSending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = _ =>
        {
            isSending.TrySetResult();
            return held.Task;
        };
        _port.Receive(Desk, PcMessageType.Manage, """{"request":1,"action":"mute"}""");
        await isSending.Task.WaitAsync(Limits.Wait);
        _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false));
        held.SetResult();
        Assert.Equal("""{"request":1,"result":"accepted"}""", await _port.NextJsonAsync());
        Assert.Equal(Denied, await _port.NextJsonAsync());
        Assert.Equal("""{"request":1,"result":"failed","reason":"notAllowed"}""", await _port.NextJsonAsync());
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public async Task SendsNothingToAPcWithVersion2()
    {
        _managed.SetOn(true);
        _port.Connect(Desk, 2);
        _port.Receive(Desk, PcMessageType.Manage, """{"request":1,"action":"mute"}""");
        _managed.SetOn(false);
        await _port.StaysSilentAsync();
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public async Task TellsThatThePcIsLocked()
    {
        await ConnectAsync();
        _managed.SetLocked(true);
        Assert.Contains("\"locked\":true", await _port.NextJsonAsync());
        _managed.SetLocked(false);
        Assert.Equal(Usual, await _port.NextJsonAsync());
    }

    [Fact]
    public async Task ANewSessionGetsTheStateAgain()
    {
        await ConnectAsync();
        _port.Connect(Desk, 3);
        Assert.Equal(Usual, await _port.NextJsonAsync());
    }

    private async Task ConnectAsync()
    {
        _managed.SetOn(true);
        _port.Connect(Desk, 3);
        Assert.Equal((Desk, PcMessageType.ManageState, Usual), await _port.NextAsync());
    }

    private async Task<string> AnswerAsync(string command, bool skipsStates = false)
    {
        _port.Receive(Desk, PcMessageType.Manage, command);
        var answer = await _port.NextAsync();
        while (skipsStates && answer.Type == PcMessageType.ManageState) answer = await _port.NextAsync();
        return answer.Json;
    }
}
