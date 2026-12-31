using System.Buffers.Binary;
using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Content;

public sealed class ContentLooksTests : IDisposable
{
    private const string Phone = "pc:0011";
    private const string Tablet = "pc:0022";
    private const string Ready = """{"photos":"ready"}""";
    private readonly TestFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly FakePort _port = new();
    private readonly DeviceProfileStore _profiles;
    private readonly ContentLooks _looks;
    private readonly ConcurrentQueue<(string Address, int Look)> _sent = [];

    public ContentLooksTests()
    {
        _profiles = _folder.Profiles();
        foreach (var address in new[] { Phone, Tablet })
            _profiles.Save(new DeviceProfile(address, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        _port.OnSent = (address, type, content) =>
        {
            Assert.Equal(PcMessageType.ContentOn, type);
            _sent.Enqueue((address, BinaryPrimitives.ReadInt32LittleEndian(content)));
        };
        _looks = new(_port, _profiles, _clock);
        _looks.SetOn(true);
    }

    public void Dispose()
    {
        _looks.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task ALookBeginsWhenThePageIsVisibleAndTheAreaUsable()
    {
        _looks.SetVisible(Phone);
        _port.Connect(Phone, 4);
        await NothingIsSentAsync();
        _port.Receive(Phone, PcMessageType.ContentState, Ready);
        await SentAsync(1);
        _port.Receive(Phone, PcMessageType.ContentState, """{"photos":"some"}""");
        await NothingIsSentAsync(1);
    }

    [Theory]
    [InlineData("off")]
    [InlineData("none")]
    [InlineData("missing")]
    [InlineData("locked")]
    public async Task NoLookBeginsWithoutAUsableArea(string state)
    {
        await SeeAsync(state, begins: false);
        await NothingIsSentAsync();
    }

    [Theory]
    [InlineData("off")]
    [InlineData("none")]
    [InlineData("missing")]
    public async Task ALookEndsWithTheAreaAndANewOneBeginsWhenItComesBack(string state)
    {
        await SeeAsync("ready");
        Tell(state);
        await SentAsync(1, 0);
        Tell("ready");
        await SentAsync(1, 0, 2);
    }

    [Fact]
    public async Task ALockOfThePhoneDoesNotEndTheLook()
    {
        await SeeAsync("ready");
        Tell("locked");
        Assert.Equal(ContentStatus.Locked, _looks.For(Phone).Status);
        Tell("ready");
        await NothingIsSentAsync(1);
    }

    [Fact]
    public async Task ALockOfThePcEndsTheLookAndUnlockingBeginsANewOne()
    {
        await SeeAsync("ready");
        _looks.SetLocked(true);
        await SentAsync(1, 0);
        _looks.SetLocked(false);
        await SentAsync(1, 0, 2);
    }

    [Fact]
    public async Task TheSwitchEndsTheLookAndIsOffAtFirst()
    {
        await SeeAsync("ready");
        _clock.Advance(30);
        var changes = Changes();
        _looks.SetOn(false);
        await SentAsync(1, 0);
        Assert.Equal(new ContentView(ContentStatus.SwitchOff), _looks.For(Phone));
        Assert.Equal(ContentStatus.SwitchOff, _looks.For(Tablet).Status);
        Assert.Equal(1, changes());
        using var others = new ContentLooks(_port, _profiles, _clock);
        others.SetVisible(Phone);
        _port.Connect(Phone, 4);
        _port.Receive(Phone, PcMessageType.ContentState, Ready);
        await NothingIsSentAsync(1, 0);
    }

    [Fact]
    public async Task TheLookGoesOnFor60SecondsAfterThePageWasLeft()
    {
        await SeeAsync("ready");
        _looks.SetVisible(null);
        _clock.Advance(59);
        await NothingIsSentAsync(1);
        _looks.SetVisible(Phone);
        _clock.Advance(100);
        await NothingIsSentAsync(1);
        _looks.SetVisible(null);
        _clock.Advance(60);
        await SentAsync(1, 0);
        _looks.SetVisible(Phone);
        await SentAsync(1, 0, 2);
    }

    [Fact]
    public async Task SayingAgainThatNoPageIsVisibleDoesNotProlongTheLook()
    {
        await SeeAsync("ready");
        _looks.SetVisible(null);
        _clock.Advance(40);
        _looks.SetVisible(null);
        _clock.Advance(20);
        await SentAsync(1, 0);
    }

    [Fact]
    public async Task EachSessionBeginsWith1AndForgetsTheState()
    {
        await SeeAsync("ready");
        _port.Disconnect(Phone);
        Assert.Equal(ContentStatus.NotConnected, _looks.For(Phone).Status);
        _port.Connect(Phone, 4);
        Assert.Equal(ContentStatus.Waiting, _looks.For(Phone).Status);
        await NothingIsSentAsync(1);
        Tell("ready");
        await SentAsync(1, 1);
    }

    [Fact]
    public async Task EachPhoneHasItsOwnLook()
    {
        await SeeAsync("ready");
        _port.Connect(Tablet, 4);
        _port.Receive(Tablet, PcMessageType.ContentState, Ready);
        await NothingIsSentAsync(1);
        _looks.SetVisible(Tablet);
        await Limits.Until(() => _sent.Contains((Tablet, 1)));
        _clock.Advance(60);
        await Limits.Until(() => _sent.Contains((Phone, 0)));
        Assert.Equal(3, _sent.Count);
    }

    [Fact]
    public async Task AnotherPcAndADeviceThatIsNotApprovedGetNoLook()
    {
        _profiles.Save(new DeviceProfile(Phone, "Desk") { Approved = true });
        _profiles.Save(new DeviceProfile(Tablet, "Tablet") { Kind = DeviceKind.Phone });
        foreach (var address in new[] { Phone, Tablet })
        {
            _looks.SetVisible(address);
            _port.Connect(address, 4);
            _port.Receive(address, PcMessageType.ContentState, Ready);
        }
        await NothingIsSentAsync();
    }

    [Theory]
    [InlineData("off", ContentStatus.Off)]
    [InlineData("none", ContentStatus.None)]
    [InlineData("missing", ContentStatus.Missing)]
    [InlineData("locked", ContentStatus.Locked)]
    [InlineData("some", ContentStatus.Connecting)]
    [InlineData("ready", ContentStatus.Connecting)]
    public async Task TheStatusFollowsTheState(string state, ContentStatus status)
    {
        await SeeAsync(state, begins: false);
        Assert.Equal(new ContentView(status), _looks.For(Phone));
    }

    [Theory]
    [InlineData("some", ContentStatus.Some)]
    [InlineData("ready", ContentStatus.Ready)]
    public async Task TheStatusIsReadyWithTheConnection(string state, ContentStatus status)
    {
        await SeeAsync(state);
        _port.OpenContent(Phone, 1, true);
        Assert.Equal(new ContentView(status), _looks.For(Phone));
        _port.OpenContent(Phone, 1, false);
        Assert.Equal(new ContentView(ContentStatus.Reconnecting), _looks.For(Phone));
    }

    [Fact]
    public async Task AConnectionOfAnotherLookDoesNotCount()
    {
        await SeeAsync("ready");
        _port.OpenContent(Phone, 2, true);
        Assert.Equal(ContentStatus.Connecting, _looks.For(Phone).Status);
        _port.OpenContent(Phone, 1, true);
        _port.OpenContent(Phone, 2, false);
        Assert.Equal(ContentStatus.Ready, _looks.For(Phone).Status);
    }

    [Fact]
    public async Task APhoneThatSaysNothingFor5SecondsNeedsAnUpdate()
    {
        _port.Connect(Phone, 4);
        _clock.Advance(4.9);
        Assert.Equal(ContentStatus.Waiting, _looks.For(Phone).Status);
        var changes = Changes();
        _clock.Advance(0.1);
        Assert.Equal((ContentStatus.NeedsUpdate, 1), (_looks.For(Phone).Status, changes()));
        _looks.SetVisible(Phone);
        Tell("ready");
        await SentAsync(1);
        Assert.Equal(ContentStatus.Connecting, _looks.For(Phone).Status);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task APhoneBelowVersion4NeedsAnUpdateAtOnceAndGetsNoLook(int version)
    {
        var changes = Changes();
        _looks.SetVisible(Phone);
        _port.Connect(Phone, version);
        Assert.Equal((ContentStatus.NeedsUpdate, true), (_looks.For(Phone).Status, changes() > 0));
        Tell("ready");
        await NothingIsSentAsync();
        Assert.Equal(ContentStatus.NeedsUpdate, _looks.For(Phone).Status);

        _port.Disconnect(Phone);
        Assert.Equal(ContentStatus.NotConnected, _looks.For(Phone).Status);
        _port.Connect(Phone, version);
        _port.Connect(Phone, 4);
        Assert.Equal(ContentStatus.Waiting, _looks.For(Phone).Status);
        _port.Connect(Phone, version);
        Assert.Equal(ContentStatus.NeedsUpdate, _looks.For(Phone).Status);
    }

    [Fact]
    public void APcBelowVersion4IsNotAPhoneThatNeedsAnUpdate()
    {
        _profiles.Save(new DeviceProfile(Phone, "Desk") { Approved = true });
        _port.Connect(Phone, 3);
        Assert.Equal(ContentStatus.NotConnected, _looks.For(Phone).Status);
    }

    [Theory]
    [InlineData("ready", ContentStatus.Reconnecting)]
    [InlineData("locked", ContentStatus.Locked)]
    public async Task After30SecondsWithoutAConnectionTheUserCanTryAgain(string state, ContentStatus status)
    {
        await SeeAsync("ready");
        _port.OpenContent(Phone, 1, true);
        _clock.Advance(100);
        Assert.False(_looks.For(Phone).CanRetry);
        Tell(state);
        _port.OpenContent(Phone, 1, false);
        _clock.Advance(29.9);
        _looks.Retry(Phone);
        Assert.Equal(new ContentView(status), _looks.For(Phone));
        _clock.Advance(0.1);
        Assert.Equal(new ContentView(status, CanRetry: true), _looks.For(Phone));

        _looks.Retry(Phone);
        await SentAsync(1, 2);
        Assert.Equal(new ContentView(status), _looks.For(Phone));
        _clock.Advance(30);
        Assert.True(_looks.For(Phone).CanRetry);
    }

    [Fact]
    public async Task NothingIsOfferedAfterTheLook()
    {
        await SeeAsync("ready");
        _clock.Advance(30);
        _looks.SetLocked(true);
        _looks.Retry(Phone);
        Assert.False(_looks.For(Phone).CanRetry);
        await SentAsync(1, 0);
    }

    [Fact]
    public async Task ManyChangesOfTheStateAreToldOnlyWhenSomethingChanged()
    {
        await SeeAsync("ready");
        var changes = Changes();
        for (var count = 0; count < 100; count++) Tell("ready");
        Assert.Equal(0, changes());
    }

    [Fact]
    public async Task AHandlerMayAskForTheStatus()
    {
        var seen = new ConcurrentQueue<ContentStatus>();
        _looks.Changed += () => seen.Enqueue(Task.Run(() => _looks.For(Phone).Status).WaitAsync(Limits.Wait).GetAwaiter().GetResult());
        await SeeAsync("ready");
        Assert.Contains(ContentStatus.Connecting, seen);
    }

    private Func<int> Changes()
    {
        var count = 0;
        _looks.Changed += () => count++;
        return () => count;
    }

    private async Task SeeAsync(string state, bool begins = true)
    {
        _looks.SetVisible(Phone);
        _port.Connect(Phone, 4);
        Tell(state);
        if (begins) await SentAsync(1);
    }

    private void Tell(string state) => _port.Receive(Phone, PcMessageType.ContentState, "{\"photos\":\"" + state + "\"}");

    private async Task SentAsync(params int[] looks)
    {
        await Limits.Until(() => _sent.Count >= looks.Length);
        await NothingIsSentAsync(looks);
    }

    private async Task NothingIsSentAsync(params int[] before)
    {
        await Task.Delay(50);
        Assert.Equal(before, _sent.Select(message => message.Look));
    }
}
