using System.Collections.Concurrent;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class PcWakeTests : IDisposable
{
    private const string Laptop = "pc:laptop";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly ManualClock _clock = new();
    private readonly FakeWake _wake;
    private readonly ConcurrentQueue<StatusMessage> _notices = [];
    private readonly PcManager _manager;

    public PcWakeTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Laptop, "Laptop") { Approved = true });
        _wake = new(_clock);
        _manager = new(_port, _profiles, _wake.Sender, _clock);
        _manager.Notice += _notices.Enqueue;
    }

    public void Dispose()
    {
        _manager.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void LearnsTheAddressesWhileTheSwitchIsOn()
    {
        _manager.SetOn(true);
        _port.Connect(Laptop, 3);
        Receive("0a1b2c3d4e5f");
        Assert.Equal(["0a1b2c3d4e5f"], _folder.Profiles().For(Laptop)!.WakeAddresses);
        Assert.False(_manager.For(Laptop)!.CanWake);
        _port.Disconnect(Laptop);
        Assert.True(_manager.For(Laptop)!.CanWake);
        Assert.Null(_manager.For(Laptop)!.State);
    }

    [Fact]
    public void LearnsTheLastStateWhenTheSwitchIsTurnedOn()
    {
        _port.Connect(Laptop, 3);
        Receive("0a1b2c3d4e5f");
        Receive("020304050607");
        Assert.Empty(_profiles.For(Laptop)!.WakeAddresses);
        _manager.SetOn(true);
        Assert.Equal(["020304050607"], _folder.Profiles().For(Laptop)!.WakeAddresses);
    }

    [Fact]
    public void APcThatMayNotBeManagedIsNoLongerWoken()
    {
        Known();
        _port.Connect(Laptop, 3);
        _port.Receive(Laptop, PcMessageType.ManageState, """{"allowed":false}""");
        _port.Disconnect(Laptop);
        Assert.Empty(_folder.Profiles().For(Laptop)!.WakeAddresses);
        Assert.False(_manager.For(Laptop)!.CanWake);
    }

    [Fact]
    public void AnErrorOfTheFileIsReportedAndKeepsTheSession()
    {
        _manager.SetOn(true);
        _port.Connect(Laptop, 3);
        Directory.CreateDirectory(Path.Combine(_folder.Path, "devices.json.tmp"));
        Receive("0a1b2c3d4e5f");
        Assert.Equal(MessageId.SettingsFailed, Assert.Single(_notices).Id);
        Assert.Equal(45, _manager.For(Laptop)!.State!.Volume);
    }

    [Fact]
    public async Task WakesForNinetySecondsAndThenReports()
    {
        Known();
        var changes = 0;
        _manager.Changed += () => changes++;
        _manager.Wake(Laptop);
        Assert.Equal(1, changes);
        Assert.True(_manager.For(Laptop)!.IsWaking);
        await Sent(1);
        _manager.Wake(Laptop);
        Assert.Equal(1, changes);
        _clock.Advance(1);
        await Sent(2);
        _clock.Advance(1);
        await Sent(3);
        _clock.Advance(87.9);
        Assert.True(_manager.For(Laptop)!.IsWaking);
        Assert.Empty(_notices);
        _clock.Advance(0.1);
        Assert.False(_manager.For(Laptop)!.IsWaking);
        Assert.Equal([new StatusMessage(MessageId.WakeFailed, "Laptop")], _notices);
        Assert.Equal(2, changes);
        Assert.Equal(["0a1b2c3d4e5f", "0a1b2c3d4e5f", "0a1b2c3d4e5f"], _wake.Sent);
        _manager.Wake(Laptop);
        Assert.True(_manager.For(Laptop)!.IsWaking);
        await Sent(4);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    public async Task ConnectingEndsTheWaking(int version)
    {
        Known();
        _manager.Wake(Laptop);
        await Sent(1);
        _port.Connect(Laptop, version);
        Assert.False(_manager.For(Laptop)!.IsWaking);
        _port.Disconnect(Laptop);
        Assert.False(_manager.For(Laptop)!.IsWaking);
        await StaysQuiet();
    }

    [Fact]
    public async Task TheSwitchEndsTheWaking()
    {
        Known();
        _manager.Wake(Laptop);
        await Sent(1);
        _manager.SetOn(false);
        _manager.SetOn(true);
        Assert.False(_manager.For(Laptop)!.IsWaking);
        await StaysQuiet();
    }

    [Fact]
    public async Task RemovingThePcEndsTheWaking()
    {
        Known();
        _manager.Wake(Laptop);
        await Sent(1);
        var changes = 0;
        _manager.Changed += () => changes++;
        _profiles.Update(Laptop, saved => saved!.Revoked());
        Assert.Equal(1, changes);
        Assert.Null(_manager.For(Laptop));
        await StaysQuiet();
    }

    [Fact]
    public async Task TheEndOfTheAppEndsTheWaking()
    {
        Known();
        _manager.Wake(Laptop);
        await Sent(1);
        _manager.Dispose();
        await StaysQuiet();
        _manager.Wake(Laptop);
        await StaysQuiet();
    }

    [Fact]
    public async Task WakesNothingItMayNotOrCannotWake()
    {
        _manager.SetOn(true);
        _manager.Wake(Laptop);
        _manager.Wake("pc:unknown");
        Assert.False(_manager.For(Laptop)!.IsWaking);
        Known();
        _port.Connect(Laptop, 3);
        _manager.Wake(Laptop);
        Assert.False(_manager.For(Laptop)!.IsWaking);
        _port.Disconnect(Laptop);
        _manager.SetOn(false);
        _manager.Wake(Laptop);
        await Task.Delay(100);
        Assert.Empty(_wake.Sent);
    }

    [Fact]
    public async Task TheCallerDoesNotWaitForTheNetwork()
    {
        Known();
        using var open = new ManualResetEventSlim();
        _wake.BeforeSend = () => open.Wait(Limits.Wait);
        await Task.Run(() => _manager.Wake(Laptop)).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(_manager.For(Laptop)!.IsWaking);
        Assert.Empty(_wake.Sent);
        open.Set();
        await Sent(1);
    }

    private void Receive(string wake) => _port.Receive(Laptop, PcMessageType.ManageState,
        $$"""{"allowed":true,"volume":45,"muted":false,"canSleep":false,"locked":false,"ringing":false,"wake":["{{wake}}"]}""");

    private void Known()
    {
        _manager.SetOn(true);
        _port.Connect(Laptop, 3);
        Receive("0a1b2c3d4e5f");
        _port.Disconnect(Laptop);
    }

    private async Task Sent(int count)
    {
        await Limits.Until(() => _wake.Sent.Count == count);
        await Task.Delay(50);
    }

    private async Task StaysQuiet()
    {
        _clock.Advance(100);
        await Task.Delay(100);
        Assert.Single(_wake.Sent);
        Assert.Empty(_notices);
    }
}
