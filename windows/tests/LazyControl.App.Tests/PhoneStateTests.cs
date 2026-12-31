using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class PhoneStateTests : IDisposable
{
    private static readonly DeviceProfile Phone = new("pc:phone", "Tab") { Kind = DeviceKind.Phone, Approved = true };
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly List<JsonElement> _posts = [];
    private readonly AppHost _host;
    private readonly UiBridge _bridge;

    public PhoneStateTests()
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
    [InlineData(null, false, "device.phoneOff")]
    [InlineData("off", false, "device.phoneOff")]
    [InlineData("resting", true, "device.phoneOff")]
    [InlineData("locked", true, "device.phoneLocked")]
    [InlineData("ready", false, "device.unplaced")]
    public void AConnectedPhoneShowsItsOwnState(string? state, bool typing, string key) =>
        Assert.Equal(key, UiDevice.StateKey(Phone, new(true, false, false, false, true, Control(state, typing))));

    [Fact]
    public void APlacedPhoneIsReadyWithoutCalibration() =>
        Assert.Equal("device.ready", UiDevice.StateKey(Phone.PlacedAt("A", ScreenEdge.Left), new(true, false, false, false, true, Control("ready", false))));

    [Fact]
    public void APlacedPhoneWithControlOffIsNotReady() =>
        Assert.Equal("device.phoneOff", UiDevice.StateKey(Phone.PlacedAt("A", ScreenEdge.Left), new(true, false, false, false, true, Control("off", false))));

    [Theory]
    [InlineData(false, false, "device.phoneActive")]
    [InlineData(false, true, "device.active")]
    [InlineData(true, false, "device.phoneBlocked")]
    [InlineData(true, true, "device.phoneBlocked")]
    public void AControlledPhoneSaysWhatItReceives(bool isBlocked, bool typing, string key) =>
        Assert.Equal(key, UiDevice.StateKey(Phone, new(true, true, isBlocked, false, true, Control("ready", typing))));

    [Theory]
    [InlineData(true, "device.phoneOffline")]
    [InlineData(false, "device.offline")]
    public void APhoneThatIsAwaySaysWhatToDo(bool linkIsOn, string key) =>
        Assert.Equal(key, UiDevice.StateKey(Phone, new(false, false, false, true, linkIsOn, null)));

    [Fact]
    public void OtherDevicesKeepTheirStates()
    {
        var pc = new DeviceProfile("pc:other", "Desk") { Approved = true };
        var tablet = new DeviceProfile("0011", "iPad") { Approved = true };
        Assert.Equal("device.new", UiDevice.StateKey(tablet with { Approved = false }, new(true, false, false, false, true, null)));
        Assert.Equal("device.unplaced", UiDevice.StateKey(tablet, new(true, false, false, false, true, null)));
        Assert.Equal("device.uncalibrated", UiDevice.StateKey(tablet.PlacedAt("A", ScreenEdge.Left), new(true, false, false, false, true, null)));
        Assert.Equal("device.ready", UiDevice.StateKey(pc.PlacedAt("A", ScreenEdge.Left), new(true, false, false, false, true, null)));
        Assert.Equal("device.active", UiDevice.StateKey(pc, new(true, true, false, false, true, null)));
        Assert.Equal("device.unreachable", UiDevice.StateKey(pc, new(false, false, false, true, true, null)));
        Assert.Equal("device.offline", UiDevice.StateKey(pc, new(false, false, false, false, true, null)));
    }

    [Fact]
    public void APhoneIsMouseOnlyUntilItSaysThatItTypes()
    {
        Assert.True(UiDevice.IsMouseOnly(Phone, null));
        Assert.True(UiDevice.IsMouseOnly(Phone, new("ready", false)));
        Assert.False(UiDevice.IsMouseOnly(Phone, new("ready", true)));
        Assert.False(UiDevice.IsMouseOnly(new("pc:other", "Desk") { Approved = true }, null));
    }

    [Fact]
    public void APhoneTakesAPositionSpeedAndScrollingFromThePage()
    {
        _host.Profiles.Update("pc:phone", _ => Phone);
        var screen = _host.Layout.Screens[0].Name;
        var edge = Enum.GetValues<ScreenEdge>().First(side => _host.Layout.IsOuter(screen, side));
        Receive(JsonSerializer.Serialize(new { action = "place", address = "pc:phone", monitor = screen, edge = edge.ToString() }));
        Receive("""{"action":"speed","address":"pc:phone","speed":2}""");
        Receive("""{"action":"reverseScroll","address":"pc:phone","enabled":true}""");
        Receive("""{"action":"swapCtrlCmd","address":"pc:phone","enabled":true}""");
        Assert.True(UiThread.Until(() => Device().GetProperty("reverseScroll").GetBoolean(), 3000));
        var device = Device();
        Assert.Equal(edge.ToString(), device.GetProperty("edge").GetString());
        Assert.Equal(2, device.GetProperty("speed").GetDouble());
        Assert.False(device.GetProperty("swapCtrlCmd").GetBoolean());
        Assert.True(device.GetProperty("mouseOnly").GetBoolean());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("vi")]
    public void EveryStateOfAPhoneHasAText(string language)
    {
        var texts = Texts.For(language);
        foreach (var key in new[] { "device.phoneOff", "device.phoneLocked", "device.phoneBlocked", "device.phoneOffline", "device.phoneActive" })
            Assert.NotEqual(key, texts[key]);
    }

    private static PhoneControl? Control(string? state, bool typing) => state is null ? null : new(state, typing);

    private JsonElement Device()
    {
        Receive("""{"action":"ready"}""");
        return _posts.Last(json => json.GetProperty("type").GetString() == "state").GetProperty("devices").EnumerateArray().Single();
    }

    private void Receive(string json) => UiThread.Receive(_bridge, json);
}
