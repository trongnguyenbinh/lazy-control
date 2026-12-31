using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class OneDeviceTests : IDisposable
{
    private static readonly DeviceProfile Network = new("pc:tab", "Tab") { Kind = DeviceKind.Phone, Approved = true, SendsFiles = true };
    private static readonly DeviceProfile Bluetooth = new("0011", "Galaxy") { Approved = true, Width = 900, Height = 500, Speed = 2, SwapCtrlCmd = true };
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly List<JsonElement> _posts = [];
    private readonly AppHost _host;
    private readonly UiBridge _bridge;

    public OneDeviceTests()
    {
        _host = new(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]));
        _bridge = new(_host, json => _posts.Add(JsonDocument.Parse(json).RootElement), _ => { }, _ => { });
        _host.Profiles.Save(Network);
        _host.Profiles.Save(Bluetooth);
    }

    public void Dispose()
    {
        _bridge.Dispose();
        _host.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{_name}", throwOnMissingSubKey: false);
        if (Directory.Exists(_host.Instance.DataFolder)) Directory.Delete(_host.Instance.DataFolder, recursive: true);
    }

    [Theory]
    [InlineData(null, false, "pc:tab")]
    [InlineData(null, true, "0011")]
    [InlineData("0011", false, "0011")]
    [InlineData("pc:tab", true, "pc:tab")]
    public void TheTileShowsThePartInUseOrTheNextOne(string? target, bool bluetoothIsConnected, string address)
    {
        var device = KnownDevice.Join(Network, Bluetooth)!;
        var part = UiWay.Shown(device, target, device.PartToEnter(asked => bluetoothIsConnected && asked == "0011", _ => false));
        Assert.Equal(address, part.Address);
        Assert.Equal("Tab", part.Name);
    }

    [Theory]
    [InlineData(true, DeviceWay.Bluetooth, "way.nowBluetooth")]
    [InlineData(true, DeviceWay.Network, "way.nowNetwork")]
    [InlineData(false, DeviceWay.Bluetooth, "way.nextBluetooth")]
    [InlineData(false, DeviceWay.Network, "way.nextNetwork")]
    public void TheTileNamesTheWay(bool isActive, DeviceWay way, string key) => Assert.Equal(key, UiWay.LineKey(isActive, way));

    [Theory]
    [InlineData(true, DeviceWay.Bluetooth, "pill.bluetooth")]
    [InlineData(true, DeviceWay.Network, "pill.network")]
    [InlineData(true, null, "pill.device")]
    [InlineData(false, DeviceWay.Bluetooth, "pill.device")]
    [InlineData(false, DeviceWay.Network, "pill.device")]
    public void ControllingNamesTheWayOfAJoinedDevice(bool isJoined, DeviceWay? way, string key) => Assert.Equal(key, UiWay.ControllingKey(isJoined, way));

    [Fact]
    public void EachEntryOffersTheOther()
    {
        var devices = Devices();
        Assert.Equal(2, devices.Count);
        Assert.Equal("0011", devices.Single(device => Address(device) == "pc:tab").GetProperty("candidates")[0].GetProperty("address").GetString());
        Assert.Equal("Tab", devices.Single(device => Address(device) == "0011").GetProperty("candidates")[0].GetProperty("name").GetString());
        Assert.All(devices, device => Assert.Equal(JsonValueKind.Null, device.GetProperty("joined").ValueKind));
    }

    [Fact]
    public void JoinedEntriesAreOneTileWithThePartsApart()
    {
        Receive("""{"action":"join","address":"0011","with":"pc:tab"}""");
        Until(() => Devices().Count == 1);
        var device = Devices().Single();
        Assert.Equal("pc:tab", Address(device));
        Assert.Equal("Tab", device.GetProperty("name").GetString());
        Assert.True(device.GetProperty("sendsFiles").GetBoolean());
        Assert.Equal(1, device.GetProperty("speed").GetDouble());
        Assert.Equal(0, device.GetProperty("candidates").GetArrayLength());
        var joined = device.GetProperty("joined");
        Assert.Equal("Automatic", joined.GetProperty("way").GetString());
        Assert.False(joined.GetProperty("isReachable").GetBoolean());
        Assert.Equal(_host.Texts["way.nextNetwork"], joined.GetProperty("line").GetString());
        var part = joined.GetProperty("bluetooth");
        Assert.Equal("0011", Address(part));
        Assert.Equal("Galaxy", part.GetProperty("name").GetString());
        Assert.Equal(2, part.GetProperty("speed").GetDouble());
        Assert.True(part.GetProperty("swapCtrlCmd").GetBoolean());
        Assert.False(part.GetProperty("connected").GetBoolean());
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("0011", true, true)]
    [InlineData("pc:tab", true, false)]
    [InlineData("other", false, false)]
    public void AJoinedDeviceIsReachableOverEitherWay(string connected, bool isReachable, bool isBluetoothConnected)
    {
        var device = KnownDevice.Join(Network, Bluetooth)!;
        var joined = UiJoined.From(device, false, device.Network!, address => address == connected, Texts.For("en"))!;
        Assert.Equal(isReachable, joined.IsReachable);
        Assert.Equal(isBluetoothConnected, joined.Bluetooth.Connected);
        Assert.Equal("Next control: over the network", joined.Line);
        Assert.Null(UiJoined.From(new(Bluetooth, null), false, Bluetooth, address => address == connected, Texts.For("en")));
    }

    [Fact]
    public void TheWayIsChosenAndTheTwoAreSeparated()
    {
        Receive("""{"action":"join","address":"pc:tab","with":"0011"}""");
        Receive("""{"action":"way","address":"pc:tab","way":"Bluetooth"}""");
        Until(() => Devices() is [var one] && one.GetProperty("joined").GetProperty("way").GetString() == "Bluetooth");
        Assert.Equal(_host.Texts["way.nextBluetooth"], Devices().Single().GetProperty("joined").GetProperty("line").GetString());
        Receive("""{"action":"separate","address":"pc:tab"}""");
        Until(() => Devices().Count == 2);
    }

    [Fact]
    public void RemovingTakesBothParts()
    {
        Receive("""{"action":"join","address":"pc:tab","with":"0011"}""");
        Receive("""{"action":"revoke","address":"pc:tab"}""");
        Until(() => _host.Profiles.For("0011") is { Approved: false });
        Assert.False(_host.Profiles.For("pc:tab")!.Approved);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("vi")]
    public void EveryWayHasAText(string language)
    {
        var texts = Texts.For(language);
        foreach (var key in new[] { "way.nowBluetooth", "way.nowNetwork", "way.nextBluetooth", "way.nextNetwork", "pill.bluetooth", "pill.network" })
            Assert.NotEqual(key, texts[key]);
    }

    [Fact]
    public void CandidatesOfTheSameNameAreToldApart()
    {
        var texts = Texts.For("en");
        DeviceProfile[] profiles = [new("001122AA1b2c", "Tab"), new("001122AA3D4E", "tab"), new("001122AA5F60", "Tab"), new("001122AA7788", "Pixel")];
        var candidates = UiCandidate.From(profiles, address => address is "001122AA1b2c" or "001122AA7788", texts);
        Assert.Equal(new string?[] { "Connected", "Address ends in 3D4E", "Address ends in 5F60", null }, candidates.Select(candidate => candidate.Detail));
        candidates = UiCandidate.From(profiles[..2], address => address == "001122AA3D4E", texts);
        Assert.Equal(new string?[] { "Not connected", "Connected" }, candidates.Select(candidate => candidate.Detail));
        Assert.Equal("Address ends in 1B2C", UiCandidate.From(profiles[..2], _ => true, texts)[0].Detail);
    }

    private static string? Address(JsonElement device) => device.GetProperty("address").GetString();

    private static void Until(Func<bool> isTrue) => Assert.True(UiThread.Until(isTrue, 3000));

    private List<JsonElement> Devices()
    {
        Receive("""{"action":"ready"}""");
        return _posts.Last(json => json.GetProperty("type").GetString() == "state").GetProperty("devices").EnumerateArray().ToList();
    }

    private void Receive(string json) => UiThread.Receive(_bridge, json);
}
