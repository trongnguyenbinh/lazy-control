using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class ShellTests : IDisposable
{
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly List<JsonElement> _posts = [];
    private readonly AppHost _host;
    private readonly UiBridge _bridge;

    public ShellTests()
    {
        _host = new(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]));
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
    [InlineData(null, "System")]
    [InlineData("", "System")]
    [InlineData("dark", "System")]
    [InlineData("1", "System")]
    [InlineData("System", "System")]
    [InlineData("Light", "Light")]
    [InlineData("Dark", "Dark")]
    public void ASavedThemeIsChecked(string? saved, string theme) => Assert.Equal(theme, UiTheme.From(saved));

    [Fact]
    public void TheThemeIsSavedAndShown()
    {
        Assert.Equal("System", State().GetProperty("theme").GetString());
        Receive("""{"action":"theme","theme":"Dark"}""");
        Assert.Equal("Dark", State().GetProperty("theme").GetString());
        Assert.Equal("Dark", AppInstance.From(["--instance", _name]).ReadText("Theme"));
        using var next = new AppHost(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]));
        Assert.Equal("Dark", next.Theme);
    }

    [Theory]
    [InlineData("""{"action":"theme"}""")]
    [InlineData("""{"action":"theme","theme":"Blue"}""")]
    [InlineData("""{"action":"theme","theme":2}""")]
    public void AnUnknownThemeChangesNothing(string json)
    {
        Receive(json);
        Assert.Equal("System", State().GetProperty("theme").GetString());
        Assert.Null(AppInstance.From(["--instance", _name]).ReadText("Theme"));
    }

    [Fact]
    public void TheStateSaysWhatThePageShows()
    {
        var state = State();
        Assert.Matches(@"^\d+\.\d+\.\d+$", state.GetProperty("version").GetString());
        Assert.False(state.GetProperty("isBusy").GetBoolean());
        Assert.False(state.GetProperty("pcs").GetProperty("keepsClipboard").GetBoolean());
        Assert.False(state.GetProperty("pcs").GetProperty("sharesClipboard").GetBoolean());
        Assert.Empty(state.GetProperty("devices").EnumerateArray());
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("phone", "phone")]
    [InlineData("phone,app", "phone,app")]
    [InlineData("app,nothing,,app, phone", "app")]
    [InlineData("PHONE", "")]
    public void SavedFoldedGroupsAreChecked(string? saved, string groups) => Assert.Equal(groups, string.Join(",", UiMenu.From(saved)));

    [Fact]
    public void FoldedGroupsAreSavedAndShown()
    {
        Assert.Empty(State().GetProperty("foldedGroups").EnumerateArray());
        Receive("""{"action":"foldGroup","group":"phone","enabled":true}""");
        Receive("""{"action":"foldGroup","group":"share","enabled":true}""");
        Receive("""{"action":"foldGroup","group":"share","enabled":true}""");
        Assert.Equal("phone,share", Folded());
        using (var next = new AppHost(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name])))
            Assert.Equal(["phone", "share"], next.FoldedGroups);
        Receive("""{"action":"foldGroup","group":"phone","enabled":false}""");
        Assert.Equal("share", Folded());
        Assert.Equal("share", AppInstance.From(["--instance", _name]).ReadText("FoldedGroups"));
    }

    [Theory]
    [InlineData("""{"action":"foldGroup","enabled":true}""")]
    [InlineData("""{"action":"foldGroup","group":"nothing","enabled":true}""")]
    [InlineData("""{"action":"foldGroup","group":"phone"}""")]
    [InlineData("""{"action":"foldGroup","group":"phone,app","enabled":true}""")]
    public void AnUnknownGroupChangesNothing(string json)
    {
        Receive(json);
        Assert.Equal("", Folded());
        Assert.Null(AppInstance.From(["--instance", _name]).ReadText("FoldedGroups"));
    }

    private string Folded() => string.Join(",", State().GetProperty("foldedGroups").EnumerateArray().Select(group => group.GetString()));

    [Fact]
    public void TheSwitchForPhotosIsOffAtFirstAndKept()
    {
        Assert.False(State().GetProperty("pcs").GetProperty("showsPhotos").GetBoolean());
        Receive("""{"action":"phonePhotos","enabled":true}""");
        Assert.True(State().GetProperty("pcs").GetProperty("showsPhotos").GetBoolean());
        Assert.True(AppInstance.From(["--instance", _name]).ReadSwitch("PhonePhotos"));
        using var next = new AppHost(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]));
        Assert.True(next.Pcs.ShowsPhotos);
    }

    [Fact]
    public void ThePageForPhotosIsAnsweredWithItsStatus()
    {
        Receive("""{"action":"photosPage","enabled":true}""");
        Assert.Equal("NoPhone", _posts.Last(json => json.GetProperty("type").GetString() == "photos").GetProperty("status").GetString());
    }

    [Fact]
    public void OnlyAnApprovedPhoneIsOnThePageForPhotos()
    {
        _host.Profiles.Save(new("pc:desk", "Desk") { Approved = true });
        _host.Profiles.Save(new("pc:phone", "Tab") { Kind = DeviceKind.Phone });
        Assert.Equal(("NoPhone", 0), Photos());
        _host.Profiles.Save(new("pc:phone", "Tab") { Kind = DeviceKind.Phone, Approved = true });
        Assert.Equal(("SwitchOff", 1), Photos());
    }

    private (string?, int) Photos()
    {
        Receive("""{"action":"photosPage","enabled":true}""");
        var photos = _posts.Last(json => json.GetProperty("type").GetString() == "photos");
        return (photos.GetProperty("status").GetString(), photos.GetProperty("phones").GetArrayLength());
    }

    [Fact]
    public void ReturningIsAKnownCommand()
    {
        _posts.Clear();
        Receive("""{"action":"returnLocal"}""");
        Assert.False(UiThread.Until(() => _posts.Count > 0, 200));
        Receive("""{"action":"unknown"}""");
        Assert.True(UiThread.Until(() => _posts.Count > 0, 3000));
    }

    private void Receive(string json) => UiThread.Receive(_bridge, json);

    private JsonElement State()
    {
        Receive("""{"action":"ready"}""");
        return _posts.Last(json => json.GetProperty("type").GetString() == "state");
    }
}
