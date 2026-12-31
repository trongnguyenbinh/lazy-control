using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Automation;

public sealed class AutomationsTests : IDisposable
{
    private const string Desk = "pc:desk";
    private const string Tab = "pc:tab";
    private const string Blue = "AA:BB";
    private readonly TestFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _ran = [];
    private readonly HashSet<string> _away = [Desk, Tab, Blue];
    private readonly DeviceProfileStore _profiles;
    private readonly ActivityLog _log;
    private readonly ActivityDevices _devices;
    private readonly Automations _automations;

    public AutomationsTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true });
        _profiles.Save(new DeviceProfile(Tab, "Tab") { Approved = true, Kind = DeviceKind.Phone });
        _profiles.Save(new DeviceProfile(Blue, "Tab blue") { Approved = true });
        _profiles.Save(new DeviceProfile("pc:stranger", "Stranger"));
        _log = new(_clock);
        _devices = new(_profiles);
        _automations = Create(isOn: true);
    }

    private string File => Path.Combine(_folder.Path, "automations.json");

    public void Dispose()
    {
        _automations.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [InlineData(ActivityEvent.Connected, AutomationEvent.Connects)]
    [InlineData(ActivityEvent.ControlledBegan, AutomationEvent.TakesControl)]
    [InlineData(ActivityEvent.FilesArrived, AutomationEvent.FilesArrive)]
    public void ARuleRunsAtOnce(ActivityEvent what, AutomationEvent when)
    {
        Assert.True(_automations.Add(when, Desk, AutomationAction.Mute));
        Happens(what, Desk);
        Assert.Equal(["Mute Desk"], _ran);
        Assert.Equal(DateTimeOffset.UnixEpoch, _automations.Rules.Single().Ran);
    }

    [Fact]
    public void OtherEventsAndOtherDevicesRunNothing()
    {
        _automations.Add(AutomationEvent.Connects, Desk, AutomationAction.Lock);
        Happens(ActivityEvent.Connected, Tab);
        Happens(ActivityEvent.ControlBegan, Desk);
        Happens(ActivityEvent.ControlledEnded, Desk);
        Happens(ActivityEvent.FilesNotArrived, Desk);
        _log.Add(new(ActivityEvent.LinkMade));
        Assert.Empty(_ran);
    }

    [Fact]
    public void ARuleWithoutADeviceIsForEach()
    {
        _automations.Add(AutomationEvent.Connects, null, AutomationAction.Show);
        Happens(ActivityEvent.Connected, Desk);
        _clock.Advance(10);
        Happens(ActivityEvent.Connected, Tab);
        Assert.Equal(["Show Desk", "Show Tab"], _ran);
    }

    [Fact]
    public void LeavingCountsAfter30Seconds()
    {
        _automations.Add(AutomationEvent.Leaves, Tab, AutomationAction.Lock);
        Happens(ActivityEvent.Disconnected, Tab);
        _clock.Advance(29);
        Assert.Empty(_ran);
        _clock.Advance(1);
        Assert.Equal(["Lock Tab"], _ran);
        _clock.Advance(120);
        Assert.Single(_ran);
    }

    [Fact]
    public void ComingBackInTimeIsNotLeaving()
    {
        _automations.Add(AutomationEvent.Leaves, Tab, AutomationAction.Lock);
        Happens(ActivityEvent.Disconnected, Tab);
        _clock.Advance(20);
        Happens(ActivityEvent.Connected, Tab);
        _clock.Advance(60);
        Assert.Empty(_ran);
        Happens(ActivityEvent.Disconnected, Tab);
        _clock.Advance(20);
        Happens(ActivityEvent.Disconnected, Tab);
        _clock.Advance(29);
        Assert.Empty(_ran);
        _clock.Advance(1);
        Assert.Single(_ran);
    }

    [Fact]
    public void ADeviceThatIsNotAwayOrWasRemovedHasNotLeft()
    {
        _automations.Add(AutomationEvent.Leaves, null, AutomationAction.Lock);
        _away.Remove(Tab);
        Happens(ActivityEvent.Disconnected, Tab);
        Happens(ActivityEvent.Disconnected, Desk);
        _profiles.Remove(Desk);
        _clock.Advance(60);
        Assert.Empty(_ran);
    }

    [Fact]
    public void TurningOffStopsRunningAndWaiting()
    {
        _automations.Add(AutomationEvent.Connects, null, AutomationAction.Show);
        _automations.Add(AutomationEvent.Leaves, null, AutomationAction.Lock);
        Happens(ActivityEvent.Disconnected, Tab);
        _automations.SetOn(false);
        Happens(ActivityEvent.Connected, Desk);
        Happens(ActivityEvent.Disconnected, Desk);
        _automations.SetOn(true);
        _clock.Advance(60);
        Assert.Empty(_ran);
    }

    [Fact]
    public void ARuleThatIsOffRunsNothing()
    {
        _automations.Add(AutomationEvent.Connects, Desk, AutomationAction.Lock);
        Assert.True(_automations.SetRule(1, false));
        Happens(ActivityEvent.Connected, Desk);
        Assert.Empty(_ran);
        Assert.False(_automations.SetRule(2, true));
    }

    [Fact]
    public void ARuleRestsFor10Seconds()
    {
        _automations.Add(AutomationEvent.Connects, Desk, AutomationAction.Lock);
        Happens(ActivityEvent.Connected, Desk);
        _clock.Advance(9);
        Happens(ActivityEvent.Connected, Desk);
        Assert.Single(_ran);
        _clock.Advance(1);
        Happens(ActivityEvent.Connected, Desk);
        Assert.Equal(2, _ran.Count);
    }

    [Fact]
    public void AJoinedDeviceKeepsItsRules()
    {
        _automations.Add(AutomationEvent.Connects, Blue, AutomationAction.Mute);
        _profiles.Join(Tab, Blue);
        _profiles.Join(Blue, Tab);
        Assert.True(_profiles.DeviceOf(Blue)!.IsJoined);
        Happens(ActivityEvent.Connected, Tab);
        Assert.Equal(["Mute Tab"], _ran);
    }

    [Fact]
    public void OnlyNewRulesForPairedDevicesAreAdded()
    {
        Assert.False(_automations.Add(AutomationEvent.Connects, "pc:unknown", AutomationAction.Lock));
        Assert.False(_automations.Add(AutomationEvent.Connects, "pc:stranger", AutomationAction.Lock));
        Assert.True(_automations.Add(AutomationEvent.Connects, Desk, AutomationAction.Lock));
        Assert.False(_automations.Add(AutomationEvent.Connects, Desk, AutomationAction.Lock));
        Assert.True(_automations.Add(AutomationEvent.Connects, null, AutomationAction.Lock));
        Assert.Equal([1, 2], _automations.Rules.Select(rule => rule.Number));
        Assert.True(_automations.Remove(2));
        Assert.False(_automations.Remove(2));
        Assert.True(_automations.Add(AutomationEvent.Leaves, null, AutomationAction.Lock));
        Assert.Equal([1, 3], _automations.Rules.Select(rule => rule.Number));
    }

    [Fact]
    public void ThereAreAtMost32Rules()
    {
        for (var index = 0; index < 11; index++) _profiles.Save(new DeviceProfile($"pc:{index}", $"PC {index}") { Approved = true });
        var added = Enumerable.Range(0, 11).SelectMany(index => Enum.GetValues<AutomationAction>().Select(action =>
            _automations.Add(AutomationEvent.Connects, $"pc:{index}", action))).ToList();
        Assert.Equal(32, added.Count(isAdded => isAdded));
        Assert.False(added[32]);
    }

    [Fact]
    public void RulesAreKept()
    {
        _automations.Add(AutomationEvent.Leaves, Tab, AutomationAction.Lock);
        _automations.Add(AutomationEvent.Connects, null, AutomationAction.Unmute);
        _automations.SetRule(2, false);
        using var next = Create(isOn: true);
        Assert.Equal([new(1, AutomationEvent.Leaves, Tab, AutomationAction.Lock), new(2, AutomationEvent.Connects, null, AutomationAction.Unmute, false)], next.Rules);
        Assert.False(System.IO.File.Exists(File + ".bad"));
    }

    [Theory]
    [InlineData("[", 0)]
    [InlineData("null", 0)]
    [InlineData("{}", 0)]
    [InlineData("""[{"when":"Connects","do":"Lock","isOn":true},{"when":"Explodes","do":"Lock","isOn":true}]""", 1)]
    [InlineData("""[{"when":"Connects","do":"Lock","isOn":true},{"when":"Connects","do":2,"isOn":true}]""", 1)]
    [InlineData("""[{"when":"Connects","do":"Lock","isOn":true},{"when":"Connects","device":"","do":"Mute"},null,7]""", 1)]
    [InlineData("""[{"when":"Connects","do":"Lock","isOn":true},{"when":"Connects","do":"Lock"}]""", 1)]
    [InlineData("""[{"when":"Connects","do":"Lock","isOn":true},{"when":"Connects","device":"\ud800","do":"Mute"}]""", 1)]
    public void ADamagedFileIsKeptAsACopy(string saved, int count)
    {
        System.IO.File.WriteAllText(File, saved);
        using var next = Create(isOn: true);
        Assert.Equal(count, next.Rules.Count);
        Assert.Equal(saved, System.IO.File.ReadAllText(File + ".bad"));
    }

    [Fact]
    public void AFileThatCannotBeReadIsNotReplaced()
    {
        const string saved = """[{"when":"Connects","do":"Lock","isOn":true}]""";
        System.IO.File.WriteAllText(File, saved);
        Automations next;
        using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.None)) next = Create(isOn: true);
        using (next)
        {
            Assert.Empty(next.Rules);
            Assert.Throws<IOException>(() => next.Add(AutomationEvent.Leaves, null, AutomationAction.Lock));
            Assert.Empty(next.Rules);
        }
        Assert.Equal(saved, System.IO.File.ReadAllText(File));
    }

    [Fact]
    public void NothingRunsAfterTheEnd()
    {
        _automations.Add(AutomationEvent.Connects, null, AutomationAction.Show);
        _automations.Add(AutomationEvent.Leaves, null, AutomationAction.Lock);
        Happens(ActivityEvent.Disconnected, Tab);
        _automations.Dispose();
        Happens(ActivityEvent.Connected, Desk);
        _clock.Advance(60);
        Assert.Empty(_ran);
    }

    private Automations Create(bool isOn) =>
        new(new(File), _log, _devices, _profiles, _away.Contains, (rule, name) => _ran.Add($"{rule.Do} {name}"), isOn, _clock);

    private void Happens(ActivityEvent what, string address) => _log.Add(new(what, _devices.Of(address)));
}
