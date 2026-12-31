using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using LazyControl.Tests.Notices;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class NoticeStateTests : IDisposable
{
    private const string Desk = "pc:desk";
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly List<JsonElement> _posts = [];
    private readonly FakeNotices _notices = new();
    private readonly AppHost _host;
    private readonly UiBridge _bridge;

    public NoticeStateTests()
    {
        _host = new(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]), notices: _notices, players: new FakePlayers());
        _host.Profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true });
        _bridge = new(_host, json => _posts.Add(JsonDocument.Parse(json).RootElement), _ => { }, _ => { });
    }

    public void Dispose()
    {
        _bridge.Dispose();
        _host.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{_name}", throwOnMissingSubKey: false);
        if (Directory.Exists(_host.Instance.DataFolder)) Directory.Delete(_host.Instance.DataFolder, recursive: true);
    }

    [Theory]
    [InlineData("receivesNotices")]
    [InlineData("repliesToNotices")]
    [InlineData("sendsNotices")]
    [InlineData("seesPlaying")]
    public void EachPermissionIsOffAtFirstAndSwitchedAlone(string permission)
    {
        string[] all = ["receivesNotices", "repliesToNotices", "sendsNotices", "seesPlaying"];
        UiThread.Receive(_bridge, """{"action":"ready"}""");
        Assert.All(all, name => Assert.False(Device().GetProperty(name).GetBoolean()));
        UiThread.Receive(_bridge, $$"""{"action":"{{permission}}","address":"pc:desk","enabled":true}""");
        Assert.True(UiThread.Until(() => Device().GetProperty(permission).GetBoolean(), 3000));
        Assert.All(all, name => Assert.Equal(name == permission, Device().GetProperty(name).GetBoolean()));
    }

    [Fact]
    public void ThePageGetsTheSwitchesAndTheAccess()
    {
        _notices.SetAccess(NoticeAccess.Refused);
        UiThread.Receive(_bridge, """{"action":"ready"}""");
        Assert.Equal("""{"isShared":false,"showsPlayers":false,"isQuiet":false,"access":"Refused"}""", Settings());
        UiThread.Receive(_bridge, """{"action":"sharedNotices","enabled":true}""");
        Assert.True(UiThread.Until(() => Settings().Contains("\"isShared\":true"), 3000));
        Assert.Equal("""{"isShared":true,"showsPlayers":false,"isQuiet":false,"access":"Refused"}""", Settings());
    }

    [Fact]
    public void AReplyAskedForInTheWindowIsPassedToThePageOnce()
    {
        UiThread.Receive(_bridge, """{"action":"ready"}""");
        _host.Notices.Request(Desk, 7);
        Assert.True(UiThread.Until(() => _posts.Any(post => post.GetProperty("type").GetString() == "showNotice"), 3000));
        _host.Notices.SetQuiet(true);
        Assert.True(UiThread.Until(() => Settings().Contains("\"isQuiet\":true"), 3000));
        var asked = _posts.Single(post => post.GetProperty("type").GetString() == "showNotice");
        Assert.Equal(("pc:desk", 7), (asked.GetProperty("address").GetString(), asked.GetProperty("id").GetInt32()));
    }

    private JsonElement State() => _posts.Last(post => post.GetProperty("type").GetString() == "state");

    private JsonElement Device() => State().GetProperty("devices").EnumerateArray().Single(device => device.GetProperty("address").GetString() == Desk);

    private string Settings() => State().GetProperty("pcs").GetProperty("notices").GetRawText();
}
