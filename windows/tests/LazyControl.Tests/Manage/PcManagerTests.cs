using System.Collections.Concurrent;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class PcManagerTests : IDisposable
{
    private const string Laptop = "pc:laptop";
    private const string Allowed = """{"allowed":true,"volume":45,"muted":false,"canSleep":false,"locked":false,"ringing":false,"wake":[]}""";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly ManualClock _clock = new();
    private readonly ConcurrentQueue<StatusMessage> _notices = [];
    private readonly PcManager _manager;

    public PcManagerTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Laptop, "Laptop") { Approved = true });
        _manager = new(_port, _profiles, new FakeWake(_clock).Sender, _clock);
        _manager.Notice += _notices.Enqueue;
    }

    public void Dispose()
    {
        _manager.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void ShowsTheLastStateOfAConnectedPc()
    {
        var changes = 0;
        _manager.SetOn(true);
        _manager.Changed += () => changes++;
        _port.Connect(Laptop, 3);
        Assert.Null(_manager.For(Laptop)!.State);
        changes = 0;
        _port.Receive(Laptop, PcMessageType.ManageState, Allowed);
        Assert.Equal(1, changes);
        Assert.Equal(45, _manager.For(Laptop)!.State!.Volume);
        _port.Receive(Laptop, PcMessageType.ManageState, """{"allowed":false}""");
        Assert.False(_manager.For(Laptop)!.State!.Allowed);
        _port.Disconnect(Laptop);
        Assert.Null(_manager.For(Laptop)!.State);
        Assert.Null(_manager.For("pc:unknown"));
    }

    [Fact]
    public async Task WithoutTheSwitchItKeepsTheStateButShowsAndSendsNothing()
    {
        _port.Connect(Laptop, 3);
        _port.Receive(Laptop, PcMessageType.ManageState, Allowed);
        Assert.Null(_manager.For(Laptop));
        _manager.Send(Laptop, ManageAction.Mute);
        await _port.StaysSilentAsync();
        _manager.SetOn(true);
        Assert.True(_manager.IsOn);
        Assert.Equal(45, _manager.For(Laptop)!.State!.Volume);
    }

    [Fact]
    public async Task NumbersTheCommandsOfASession()
    {
        Connect();
        _manager.Send(Laptop, ManageAction.Volume, 30);
        Assert.Equal((Laptop, PcMessageType.Manage, """{"request":1,"action":"volume","value":30}"""), await _port.NextAsync());
        _manager.Send(Laptop, ManageAction.StopRing, 5);
        Assert.Equal("""{"request":2,"action":"stopRing"}""", await _port.NextJsonAsync());
    }

    [Theory]
    [InlineData(ManageAction.Volume, null)]
    [InlineData(ManageAction.Volume, -1)]
    [InlineData(ManageAction.Volume, 101)]
    [InlineData((ManageAction)99, null)]
    public async Task SendsNoWrongCommand(ManageAction action, int? value)
    {
        Connect();
        _manager.Send(Laptop, action, value);
        await _port.StaysSilentAsync();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public async Task SendsNothingToAnOlderPc(int version)
    {
        _manager.SetOn(true);
        _port.Connect(Laptop, version);
        _port.Receive(Laptop, PcMessageType.ManageState, Allowed);
        Assert.Null(_manager.For(Laptop)!.State);
        _manager.Send(Laptop, ManageAction.Mute);
        await _port.StaysSilentAsync();
    }

    [Theory]
    [InlineData("""{"request":1,"result":"refused","reason":"notAllowed"}""", MessageId.ManageNotAllowed)]
    [InlineData("""{"request":1,"result":"refused","reason":"busy"}""", MessageId.ManageBusy)]
    [InlineData("""{"request":1,"result":"refused","reason":"unavailable"}""", MessageId.ManageUnavailable)]
    [InlineData("""{"request":1,"result":"failed","reason":"unavailable"}""", MessageId.ManageUnavailable)]
    [InlineData("""{"request":1,"result":"failed","reason":"error"}""", MessageId.ManageFailed)]
    [InlineData("""{"request":1,"result":"refused","reason":"locked"}""", MessageId.ManageLocked)]
    [InlineData("""{"request":1,"result":"failed","reason":"stopped"}""", MessageId.ManageStopped)]
    public async Task ReportsACommandWithoutEffectOnce(string reply, MessageId expected)
    {
        Connect();
        _manager.Send(Laptop, ManageAction.Mute);
        await _port.NextAsync();
        _port.Receive(Laptop, PcMessageType.ManageReply, reply);
        _port.Receive(Laptop, PcMessageType.ManageReply, reply);
        _clock.Advance(10);
        Assert.Equal([new StatusMessage(expected, "Laptop")], _notices);
    }

    [Fact]
    public async Task ReportsACommandWithoutAnswerAfter5Seconds()
    {
        Connect();
        _manager.Send(Laptop, ManageAction.Mute);
        await _port.NextAsync();
        _clock.Advance(4.9);
        Assert.Empty(_notices);
        _clock.Advance(0.1);
        Assert.Equal([new StatusMessage(MessageId.ManageNotConfirmed, "Laptop")], _notices);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public void ReportsACommandWhoseSessionEndedWithoutAnswer()
    {
        Connect();
        _manager.Send(Laptop, ManageAction.Mute);
        _port.Disconnect(Laptop);
        _clock.Advance(5);
        Assert.Equal([new StatusMessage(MessageId.ManageNotConfirmed, "Laptop")], _notices);
    }

    [Fact]
    public void AcceptedNeedsNoMessageButCanFailLater()
    {
        Connect();
        _manager.Send(Laptop, ManageAction.Mute);
        _manager.Send(Laptop, ManageAction.Unmute);
        _port.Receive(Laptop, PcMessageType.ManageReply, """{"request":1,"result":"accepted"}""");
        _port.Receive(Laptop, PcMessageType.ManageReply, """{"request":2,"result":"accepted"}""");
        _clock.Advance(4);
        _port.Receive(Laptop, PcMessageType.ManageReply, """{"request":2,"result":"failed","reason":"error"}""");
        _clock.Advance(10);
        Assert.Equal([new StatusMessage(MessageId.ManageFailed, "Laptop")], _notices);
    }

    [Fact]
    public void IgnoresAnswersWhileTheSwitchIsOffAndToUnknownCommands()
    {
        Connect();
        _port.Receive(Laptop, PcMessageType.ManageReply, """{"request":7,"result":"failed","reason":"error"}""");
        _manager.Send(Laptop, ManageAction.Mute);
        _manager.SetOn(false);
        _port.Receive(Laptop, PcMessageType.ManageReply, """{"request":1,"result":"failed","reason":"error"}""");
        _clock.Advance(10);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task AfterItsEndNothingHappensAnyMore()
    {
        Connect();
        _manager.Send(Laptop, ManageAction.Mute);
        await _port.NextAsync();
        _manager.Dispose();
        _manager.SetOn(true);
        _port.Connect(Laptop, 3);
        _manager.Send(Laptop, ManageAction.Mute);
        _clock.Advance(10);
        await _port.StaysSilentAsync();
        Assert.False(_manager.IsOn);
        Assert.Empty(_notices);
    }

    [Theory]
    [InlineData("refused\",\"reason\":\"busy", MessageId.ManageBusy)]
    [InlineData("failed\",\"reason\":\"locked", MessageId.ManageLocked)]
    [InlineData("cancelled", null)]
    [InlineData("ending", null)]
    public async Task TheShortTimesEndWithTheFirstResultOfTheCountdown(string result, MessageId? notice)
    {
        Connect();
        _manager.Send(Laptop, ManageAction.Restart);
        Assert.Equal("""{"request":1,"action":"restart"}""", await _port.NextJsonAsync());
        Assert.Equal([true], _port.Controls);
        Assert.Equal(CountdownKind.Restart, _manager.For(Laptop)!.OwnCountdown);
        _manager.Send(Laptop, ManageAction.ShutDown);
        await _port.StaysSilentAsync();
        Reply(1, "accepted");
        _clock.Advance(20);
        _manager.Send(Laptop, ManageAction.Mute);
        Reply(2, "refused\",\"reason\":\"busy");
        Assert.Equal([true], _port.Controls);
        _notices.Clear();
        Reply(1, result);
        Reply(1, result);
        Assert.Equal([true, false], _port.Controls);
        Assert.Null(_manager.For(Laptop)!.OwnCountdown);
        Assert.Equal(notice is { } id ? [new StatusMessage(id, "Laptop")] : [], _notices);
    }

    [Fact]
    public void AStopLongAfterEndingIsReportedOnce()
    {
        Connect();
        _manager.Send(Laptop, ManageAction.ShutDown);
        Reply(1, "accepted");
        _clock.Advance(30);
        Reply(1, "ending");
        _clock.Advance(120);
        Reply(1, "failed\",\"reason\":\"stopped");
        Reply(1, "failed\",\"reason\":\"stopped");
        Assert.Equal([new StatusMessage(MessageId.ManageStopped, "Laptop")], _notices);
        Assert.Equal([true, false], _port.Controls);
    }

    [Fact]
    public async Task TurningTheSwitchOffCancelsItsOwnCountdown()
    {
        Connect();
        _manager.Send(Laptop, ManageAction.ShutDown);
        await _port.NextAsync();
        Reply(1, "accepted");
        _manager.SetOn(false);
        Assert.Equal("""{"request":2,"action":"cancel"}""", await _port.NextJsonAsync());
        Reply(2, "accepted");
        Assert.Equal([true], _port.Controls);
        Reply(1, "cancelled");
        Assert.Equal([true, false], _port.Controls);
        _manager.SetOn(true);
        _manager.SetOn(false);
        await _port.StaysSilentAsync();
        Assert.Empty(_notices);
    }

    [Fact]
    public void TheEndOfTheSessionOrTheAppEndsTheShortTimesOnce()
    {
        Connect();
        _manager.Send(Laptop, ManageAction.Restart);
        var old = _port.Controls;
        _port.Connect(Laptop, 3);
        Assert.Equal([true], old);
        Assert.Empty(_port.Controls);
        Assert.Null(_manager.For(Laptop)!.OwnCountdown);
        _manager.Send(Laptop, ManageAction.Restart);
        _manager.Dispose();
        _manager.Dispose();
        Assert.Equal([true, false], _port.Controls);
    }

    [Theory]
    [InlineData(ManageAction.Lock)]
    [InlineData(ManageAction.Sleep)]
    public void AFailedThatFollowsALockOrSleepWithinFifteenSecondsIsReported(ManageAction action)
    {
        Connect();
        _manager.Send(Laptop, action);
        Reply(1, "accepted");
        _clock.Advance(14.9);
        Reply(1, "failed\",\"reason\":\"error");
        Assert.Equal([new StatusMessage(MessageId.ManageFailed, "Laptop")], _notices);
        _manager.Send(Laptop, action);
        Reply(2, "accepted");
        _clock.Advance(15);
        Reply(2, "failed\",\"reason\":\"error");
        Assert.Single(_notices);
    }

    private void Reply(int request, string result) =>
        _port.Receive(Laptop, PcMessageType.ManageReply, $$"""{"request":{{request}},"result":"{{result}}"}""");

    private void Connect()
    {
        _manager.SetOn(true);
        _port.Connect(Laptop, 3);
        _port.Receive(Laptop, PcMessageType.ManageState, Allowed);
    }
}
