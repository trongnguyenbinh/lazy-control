using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class PhoneSharingTests : IDisposable
{
    private static readonly DeviceProfile Phone = new("pc:phone", "Tab") { Kind = DeviceKind.Phone, Approved = true };
    private static readonly DeviceProfile Desk = new("pc:desk", "Desk") { Approved = true };
    private static readonly ManageState PhoneState = new(true, 64, false, CanSleep: false, Locked: false, Ringing: false, Wake: []);
    private static readonly ManageState PcState = new(true, 72, true, 45, false, true, false, false, null, []);
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly List<JsonElement> _posts = [];
    private readonly AppHost _host;
    private readonly UiBridge _bridge;

    public PhoneSharingTests()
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

    [Fact]
    public void APhoneShowsBatteryAndRingAndNoOtherControl()
    {
        var shown = UiManagedPc.From(Phone, View(PhoneState))!;
        Assert.True(shown is { Connected: true, Allowed: true, Battery: 64, Charging: false, Volume: null, CanRing: true, CanLock: false, CanSleep: false, CanPower: false, Hint: null });
    }

    [Theory]
    [InlineData(45, false, true)]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    public void APcKeepsItsControlsAndRingsOnlyWithAnOutput(int? volume, bool isRinging, bool canRing)
    {
        var state = PcState with { Volume = volume, Muted = volume is null ? null : false, Ringing = isRinging };
        Assert.True(UiManagedPc.From(Desk, View(state)) is { CanLock: true, CanSleep: true, CanPower: true, Hint: null } shown && shown.CanRing == canRing);
    }

    [Fact]
    public void WithoutPermissionTheHintNamesWhereToAllowIt()
    {
        Assert.True(UiManagedPc.From(Phone, View(ManageState.Denied)) is { CanRing: false, CanLock: false, CanPower: false, Hint: "manage.phoneNotAllowed" });
        Assert.True(UiManagedPc.From(Desk, View(ManageState.Denied)) is { CanRing: false, CanLock: false, CanPower: false, Hint: "manage.notAllowed" });
        Assert.Null(UiManagedPc.From(Desk, new(null, null, false, true))!.Hint);
        Assert.Null(UiManagedPc.From(Phone, View(null)));
    }

    [Fact]
    public void ThePageGivesAPhoneItsPermissions()
    {
        _host.Profiles.Save(Phone);
        foreach (var name in new[] { "receivesClipboard", "sendsClipboard", "managesThisPc", "controlsThisPc" })
        {
            Assert.False(Device().GetProperty(name).GetBoolean());
            Receive("{\"action\":\"" + name + "\",\"address\":\"pc:phone\",\"enabled\":true}");
            Assert.True(UiThread.Until(() => Device().GetProperty(name).GetBoolean(), 3000));
        }
    }

    [Theory]
    [InlineData("en")]
    [InlineData("vi")]
    public void TheNewTextsExist(string language)
    {
        var texts = Texts.For(language);
        Assert.NotEqual(texts["manage.notAllowed"], texts["manage.phoneNotAllowed"]);
        Assert.StartsWith("Tab ", texts.Describe(new(MessageId.PhoneCannotRing, "Tab")));
        Assert.All(Enum.GetValues<MessageId>(), id => Assert.True(texts.Entries.ContainsKey($"message.{id}")));
    }

    private static ManagedView View(ManageState? state) => new(state, null, false, false);

    private JsonElement Device()
    {
        Receive("""{"action":"ready"}""");
        return _posts.Last(json => json.GetProperty("type").GetString() == "state").GetProperty("devices").EnumerateArray().Single();
    }

    private void Receive(string json) => UiThread.Receive(_bridge, json);
}
