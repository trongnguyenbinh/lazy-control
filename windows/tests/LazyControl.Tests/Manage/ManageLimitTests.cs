using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class ManageLimitTests : IDisposable
{
    private const string Desk = "pc:desk";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly FakeMachine _machine = new();
    private readonly ManualClock _clock = new();
    private readonly ManagedPc _managed;

    public ManageLimitTests()
    {
        _machine.Status = _machine.Status with { CanSleep = true };
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ManagesThisPc = true });
        _managed = new(_port, _profiles, _machine, _clock);
        _managed.SetOn(true);
    }

    public void Dispose()
    {
        _managed.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task AReadThatTakesLongerThanTwoTicksIsSent()
    {
        using var finish = new ManualResetEventSlim();
        _machine.BeforeReadEnds = () => finish.Wait(Limits.Wait);
        _port.Connect(Desk, 3);
        await Limits.Until(() => _machine.Reads == 1);
        _clock.Advance(1);
        _clock.Advance(1);
        finish.Set();
        Assert.Contains("\"volume\":45", (await _port.NextAsync()).Json);
        await Task.Delay(50);
        Assert.Equal(1, _machine.Reads);
    }

    [Theory]
    [InlineData("mute")]
    [InlineData("ring")]
    public async Task ThePermissionCountsAfterWaitingForTheMachine(string action)
    {
        await ConnectAsync();
        using var finish = new ManualResetEventSlim();
        _machine.BeforeReadEnds = () => finish.Wait(Limits.Wait);
        _clock.Advance(1);
        await Limits.Until(() => _machine.Reads == 2);
        Send(1, action);
        Assert.Equal("""{"request":1,"result":"accepted"}""", (await _port.NextAsync()).Json);
        await Task.Delay(50);
        _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false));
        finish.Set();
        Assert.Equal("""{"allowed":false}""", (await _port.NextAsync()).Json);
        Assert.Equal("""{"request":1,"result":"failed","reason":"notAllowed"}""", (await _port.NextAsync()).Json);
        Assert.Empty(_machine.Calls);
        Assert.Null(_managed.RingingFor);
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("sleep")]
    public async Task ThePermissionCountsAfterTheEndOfControl(string action)
    {
        await ConnectAsync();
        _managed.ReleaseControl = () => _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false));
        Send(1, action);
        Assert.Equal("""{"request":1,"result":"accepted"}""", (await _port.NextAsync()).Json);
        Assert.Equal("""{"allowed":false}""", (await _port.NextAsync()).Json);
        Assert.Equal("""{"request":1,"result":"failed","reason":"notAllowed"}""", (await _port.NextAsync()).Json);
        Assert.Empty(_machine.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFloodWhileNothingCanBeSentStaysBounded(bool isAllowed)
    {
        if (!isAllowed) _profiles.Update(Desk, saved => saved!.WithManagesThisPc(false));
        _port.Connect(Desk, 3);
        await _port.NextAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = _ =>
        {
            isHeld.TrySetResult();
            return held.Task;
        };
        Send(1, "mute");
        await isHeld.Task.WaitAsync(Limits.Wait);
        for (var request = 2; request <= 5000; request++)
        {
            Send(request, "mute");
            if (request % 50 == 0) _clock.Advance(1);
        }
        held.SetResult();
        var replies = 0;
        Send(6000, "mute");
        while (true)
        {
            await Task.Delay(1000);
            var count = _port.CountSent();
            if (count == 0) break;
            replies += count;
        }
        Assert.InRange(replies, 1, 100);
        Assert.InRange(_machine.Calls.Count, isAllowed ? 1 : 0, isAllowed ? 20 : 0);
        _clock.Advance(1);
        Send(6001, "mute");
        var next = await _port.NextAsync();
        while (next.Type != PcMessageType.ManageReply) next = await _port.NextAsync();
        Assert.StartsWith("""{"request":6001,"result":""", next.Json);
    }

    [Fact]
    public async Task OneFailedCommandDoesNotStopTheNextOnes()
    {
        await ConnectAsync();
        _machine.Failure = new NotSupportedException("broken");
        Send(1, "ring");
        Assert.Equal("""{"request":1,"result":"accepted"}""", await NextReplyAsync());
        Assert.Equal("""{"request":1,"result":"failed","reason":"error"}""", await NextReplyAsync());
        _machine.Failure = null;
        Send(2, "mute");
        Assert.Equal("""{"request":2,"result":"accepted"}""", await NextReplyAsync());
        await Limits.Until(() => _machine.Calls.Contains("mute True") || _machine.Status.Muted == true);
    }

    [Fact]
    public async Task OneFailedSendDoesNotStopTheNextOnes()
    {
        await ConnectAsync();
        _port.BeforeSend = _ => throw new NotSupportedException("broken");
        Send(1, "mute");
        await Task.Delay(50);
        _port.BeforeSend = _ => Task.CompletedTask;
        Send(2, "mute");
        Assert.Equal("""{"request":2,"result":"accepted"}""", (await _port.NextAsync()).Json);
        await Limits.Until(() => _machine.Calls.Count == 1);
    }

    [Fact]
    public async Task AfterItsEndNothingHappensAnyMore()
    {
        await ConnectAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = _ => held.Task;
        Send(1, "mute");
        await Task.Delay(50);
        _managed.Dispose();
        held.SetResult();
        await _port.NextAsync();
        var reads = _machine.Reads;
        _managed.SetOn(false);
        _managed.SetOn(true);
        _managed.SetLocked(true);
        _port.Connect(Desk, 3);
        Send(2, "mute");
        _clock.Advance(5);
        await _port.StaysSilentAsync();
        Assert.Empty(_machine.Calls);
        Assert.Equal(reads, _machine.Reads);
    }

    private async Task ConnectAsync()
    {
        _port.Connect(Desk, 3);
        Assert.Equal(PcMessageType.ManageState, (await _port.NextAsync()).Type);
    }

    private async Task<string> NextReplyAsync()
    {
        var next = await _port.NextAsync();
        while (next.Type != PcMessageType.ManageReply) next = await _port.NextAsync();
        return next.Json;
    }

    private void Send(int request, string action) =>
        _port.Receive(Desk, PcMessageType.Manage, $$"""{"request":{{request}},"action":"{{action}}"}""");
}
