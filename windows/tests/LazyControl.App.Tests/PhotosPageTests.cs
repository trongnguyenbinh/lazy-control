using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text.Json;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.AppTests;

public sealed class PhotosPageTests : IDisposable
{
    private const string Phone = "pc:aa";
    private const string Tablet = "pc:bb";
    private readonly TestFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly FakePort _port = new();
    private readonly DeviceProfileStore _profiles;
    private readonly ContentLooks _looks;
    private readonly PhotosPage _page;
    private readonly List<JsonElement> _posts = [];
    private readonly ConcurrentQueue<(string Address, int Look)> _sent = [];

    public PhotosPageTests()
    {
        _profiles = _folder.Profiles();
        Pair(Phone, "Phone");
        _port.OnSent = (address, _, content) => _sent.Enqueue((address, BinaryPrimitives.ReadInt32LittleEndian(content)));
        _looks = new(_port, _profiles, _clock);
        _looks.SetOn(true);
        _page = new(_looks, _looks.SetOn,
            () => [.. _profiles.All().Where(profile => profile is { IsPhone: true, Approved: true }).Select(profile => new RemoteDevice(profile.Address, profile.Name))],
            action => action(), json => _posts.Add(JsonDocument.Parse(json).RootElement), _clock);
    }

    public void Dispose()
    {
        _page.Dispose();
        _looks.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void NothingIsPostedWhileThePageIsClosed()
    {
        Connect(Phone);
        Assert.Empty(_posts);
        Open();
        Assert.Equal(("photos", "Phone", Phone), (Text("type"), Text("device"), Text("chosen")));
        Do("""{"action":"photosPage","enabled":false}""");
        _posts.Clear();
        _port.Disconnect(Phone);
        _clock.Advance(1);
        Assert.Empty(_posts);
    }

    [Fact]
    public void TheStatusFollowsThePhone()
    {
        Open();
        Assert.Equal("NotConnected", Status());
        _port.Connect(Phone, 4);
        Assert.Equal("Waiting", Status());
        foreach (var (state, status) in new[] { ("off", "Off"), ("none", "None"), ("missing", "Missing"), ("locked", "Locked"), ("some", "Connecting") })
        {
            Tell(Phone, state);
            Assert.Equal(status, Status());
        }
        _port.OpenContent(Phone, 1, true);
        Assert.Equal("Some", Status());
        Tell(Phone, "ready");
        Assert.Equal("Ready", Status());
        _port.OpenContent(Phone, 1, false);
        Assert.Equal("Reconnecting", Status());
    }

    [Fact]
    public void WithoutAPhoneAndWithTheSwitchOffThePageSaysSo()
    {
        _looks.SetOn(false);
        Open();
        Assert.Equal("SwitchOff", Status());
        _profiles.Remove(Phone);
        _page.Refresh();
        Assert.Equal(("NoPhone", ""), (Status(), Text("device")));
    }

    [Fact]
    public async Task ALookLastsAsLongAsThePageIsVisible()
    {
        Connect(Phone);
        await NothingIsSentAsync();
        Open();
        await SentAsync((Phone, 1));
        _page.SetMinimized(true);
        _clock.Advance(60);
        await SentAsync((Phone, 1), (Phone, 0));
        _page.SetMinimized(false);
        await SentAsync((Phone, 1), (Phone, 0), (Phone, 2));
        _page.Dispose();
        _clock.Advance(60);
        await SentAsync((Phone, 1), (Phone, 0), (Phone, 2), (Phone, 0));
    }

    [Fact]
    public async Task TheSwitchEndsAndBeginsTheLook()
    {
        Connect(Phone);
        Open();
        await SentAsync((Phone, 1));
        Do("""{"action":"phonePhotos","enabled":false}""");
        await SentAsync((Phone, 1), (Phone, 0));
        Assert.Equal("SwitchOff", Status());
        Do("""{"action":"phonePhotos","enabled":true}""");
        await SentAsync((Phone, 1), (Phone, 0), (Phone, 2));
    }

    [Fact]
    public async Task TheConnectedPhoneIsShownAndAnotherOneCanBeChosen()
    {
        Pair(Tablet, "Tablet");
        Connect(Tablet);
        Open();
        Assert.Equal(("Tablet", 2), (Text("device"), Last().GetProperty("phones").GetArrayLength()));
        Connect(Phone);
        _clock.Advance(1);
        Assert.Equal("Tablet", Text("device"));
        Do("""{"action":"photosPhone","address":"pc:aa"}""");
        Assert.Equal("Phone", Text("device"));
        await Limits.Until(() => _sent.Contains((Phone, 1)));
        Do("""{"action":"photosPhone","address":"pc:unknown"}""");
        Assert.Equal("Phone", Text("device"));
        _profiles.Remove(Phone);
        _page.Refresh();
        Assert.Equal("Tablet", Text("device"));
    }

    [Fact]
    public void ThePageChoosesAPhoneOnlyWhileItIsOpen()
    {
        Pair(Tablet, "Tablet");
        Connect(Tablet);
        _page.Refresh();
        _port.Disconnect(Tablet);
        Connect(Phone);
        Open();
        Assert.Equal("Phone", Text("device"));

        Close();
        _port.Disconnect(Phone);
        Connect(Tablet);
        _page.Refresh();
        Open();
        Assert.Equal("Tablet", Text("device"));
        Connect(Phone);
        Close();
        Open();
        Assert.Equal("Tablet", Text("device"));
    }

    [Fact]
    public void TheChoiceOfTheUserStaysWhileThePhoneIsAway()
    {
        Pair(Tablet, "Tablet");
        Connect(Tablet);
        Open();
        Do("""{"action":"photosPhone","address":"pc:aa"}""");
        Close();
        _page.Refresh();
        Open();
        Assert.Equal(("Phone", "NotConnected"), (Text("device"), Text("status")));
    }

    [Fact]
    public async Task TheUserCanTryAgainAfter30Seconds()
    {
        Connect(Phone);
        Open();
        await SentAsync((Phone, 1));
        Do("""{"action":"retryPhotos"}""");
        _clock.Advance(29);
        Assert.False(Last().GetProperty("canRetry").GetBoolean());
        _clock.Advance(1);
        Assert.True(Last().GetProperty("canRetry").GetBoolean());
        Do("""{"action":"retryPhotos"}""");
        await SentAsync((Phone, 1), (Phone, 2));
        _clock.Advance(1);
        Assert.False(Last().GetProperty("canRetry").GetBoolean());
    }

    [Fact]
    public void AFloodOfStatesReachesThePageAtMostFourTimesPerSecond()
    {
        Connect(Phone);
        Open();
        _posts.Clear();
        for (var count = 0; count < 100; count++)
        {
            _port.Receive(Phone, PcMessageType.ContentState, count % 2 == 0 ? """{"photos":"off"}""" : """{"photos":"missing"}""");
            _clock.Advance(0.01);
        }
        _clock.Advance(1);
        Assert.InRange(_posts.Count, 1, 5);
        Assert.Equal("Missing", Text("status"));
    }

    [Theory]
    [InlineData("""{"action":"photosPage"}""")]
    [InlineData("""{"action":"phonePhotos","enabled":"yes"}""")]
    [InlineData("""{"action":"photosPhone"}""")]
    [InlineData("""{"action":"photosPhone","address":7}""")]
    [InlineData("""{"action":"noticesPage","enabled":true}""")]
    [InlineData("[]")]
    [InlineData("{")]
    public void AnotherCommandIsNotTaken(string json) => Assert.Null(PhotosCommand.Parse(json));

    private void Pair(string address, string name) => _profiles.Save(new DeviceProfile(address, name) { Approved = true, Kind = DeviceKind.Phone });

    private void Connect(string address)
    {
        _port.Connect(address, 4);
        Tell(address, "ready");
    }

    private void Tell(string address, string state) => _port.Receive(address, PcMessageType.ContentState, "{\"photos\":\"" + state + "\"}");

    private void Open() => Do("""{"action":"photosPage","enabled":true}""");

    private void Close() => Do("""{"action":"photosPage","enabled":false}""");

    private void Do(string json) => _page.Handle(PhotosCommand.Parse(json)!);

    private JsonElement Last() => _posts[^1];

    private string Text(string name) => Last().GetProperty(name).GetString()!;

    private string Status()
    {
        _clock.Advance(0.25);
        return Text("status");
    }

    private async Task SentAsync(params (string, int)[] looks)
    {
        await Limits.Until(() => _sent.Count >= looks.Length);
        await NothingIsSentAsync(looks);
    }

    private async Task NothingIsSentAsync(params (string, int)[] before)
    {
        await Task.Delay(50);
        Assert.Equal(before, _sent);
    }
}
