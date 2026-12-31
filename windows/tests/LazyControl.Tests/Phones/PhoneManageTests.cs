using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class PhoneManageTests : IDisposable
{
    private const string Phone = "pc:phone";
    private const string Allowed = """{"allowed":true,"battery":64,"charging":false,"canSleep":false,"locked":false,"ringing":false,"wake":[]}""";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly ManualClock _clock = new();
    private readonly ConcurrentQueue<StatusMessage> _notices = [];
    private readonly PcManager _manager;

    public PhoneManageTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        _manager = new(_port, _profiles, new FakeWake(_clock).Sender, _clock);
        _manager.Notice += _notices.Enqueue;
        _manager.SetOn(true);
        _port.Connect(Phone, 4);
    }

    public void Dispose()
    {
        _manager.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void ShowsBatteryAndRingingOfAPhone()
    {
        Tell(Allowed);
        Assert.True(_manager.For(Phone) is { State: { Allowed: true, Battery: 64, Charging: false, Ringing: false }, OwnCountdown: null, IsWaking: false, CanWake: false });
        Tell("""{"allowed":true,"canSleep":false,"locked":false,"ringing":true,"wake":[]}""");
        Assert.True(_manager.For(Phone)!.State is { Battery: null, Charging: null, Ringing: true });
        Tell("""{"allowed":false}""");
        Assert.False(_manager.For(Phone)!.State!.Allowed);
    }

    [Fact]
    public void ShowsNothingElseThatAPhoneSends()
    {
        Tell("""{"allowed":true,"battery":5,"charging":true,"volume":3,"muted":true,"canSleep":true,"locked":true,"ringing":false,"countdown":"restart","wake":["0a1b2c3d4e5f"]}""");
        Assert.True(_manager.For(Phone)!.State is { Allowed: true, Battery: 5, Charging: true, Volume: null, Muted: null, CanSleep: false, Locked: false, Countdown: null, Wake.Count: 0 });
        Assert.Empty(_profiles.For(Phone)!.WakeAddresses);
        _port.Disconnect(Phone);
        Assert.True(_manager.For(Phone) is { State: null, CanWake: false });
        _manager.Wake(Phone);
        Assert.False(_manager.For(Phone)!.IsWaking);
    }

    [Fact]
    public async Task SendsOnlyRingAndStopRing()
    {
        Tell(Allowed);
        foreach (var action in new[] { ManageAction.Mute, ManageAction.Unmute, ManageAction.Lock, ManageAction.Sleep, ManageAction.Restart, ManageAction.ShutDown, ManageAction.Cancel })
            _manager.Send(Phone, action);
        _manager.Send(Phone, ManageAction.Volume, 30);
        await _port.StaysSilentAsync();
        Assert.Empty(_port.Controls);
        _manager.Send(Phone, ManageAction.Ring);
        Assert.Equal((Phone, PcMessageType.Manage, """{"request":1,"action":"ring"}"""), await _port.NextAsync());
        _manager.Send(Phone, ManageAction.StopRing);
        Assert.Equal("""{"request":2,"action":"stopRing"}""", await _port.NextJsonAsync());
    }

    [Fact]
    public async Task SendsNothingBeforeOrWithoutThePermissionOfThePhone()
    {
        _manager.Send(Phone, ManageAction.Ring);
        Tell("""{"allowed":false}""");
        _manager.Send(Phone, ManageAction.Ring);
        Tell(Allowed);
        Tell("""{"allowed":false}""");
        _manager.Send(Phone, ManageAction.StopRing);
        await _port.StaysSilentAsync();
        _clock.Advance(10);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task WithoutTheSwitchNothingIsShownOrSentAndTheStateIsKept()
    {
        _manager.SetOn(false);
        Tell(Allowed);
        Assert.Null(_manager.For(Phone));
        _manager.Send(Phone, ManageAction.Ring);
        await _port.StaysSilentAsync();
        _manager.SetOn(true);
        Assert.Equal(64, _manager.For(Phone)!.State!.Battery);
    }

    [Theory]
    [InlineData("unavailable", MessageId.PhoneCannotRing)]
    [InlineData("busy", MessageId.ManageBusy)]
    [InlineData("notAllowed", MessageId.ManageNotAllowed)]
    public async Task ARefusalOfThePhoneHasItsMessage(string reason, MessageId expected)
    {
        Tell(Allowed);
        _manager.Send(Phone, ManageAction.Ring);
        await _port.NextAsync();
        _port.Receive(Phone, PcMessageType.ManageReply, $$"""{"request":1,"result":"refused","reason":"{{reason}}"}""");
        Assert.Equal([new StatusMessage(expected, "Phone")], _notices);
    }

    [Fact]
    public async Task NoAnswerWithin5SecondsIsReported()
    {
        Tell(Allowed);
        _manager.Send(Phone, ManageAction.Ring);
        await _port.NextAsync();
        _clock.Advance(5);
        Assert.Equal([new StatusMessage(MessageId.ManageNotConfirmed, "Phone")], _notices);
    }

    private void Tell(string state) => _port.Receive(Phone, PcMessageType.ManageState, state);
}
