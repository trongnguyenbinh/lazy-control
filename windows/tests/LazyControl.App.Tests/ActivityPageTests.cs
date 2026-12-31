using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using Microsoft.Win32;

namespace LazyControl.AppTests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AloneCollection
{
    public const string Name = "Alone";
}

[Collection(AloneCollection.Name)]
public sealed class ActivityPageTests : IDisposable
{
    private const string Desk = "pc:0123456789";
    private const string Phone = "pc:phone-id";
    private const string Blue = "AA:BB:CC";
    private readonly string _folder = Directory.CreateTempSubdirectory("lazy-control-tests-").FullName;
    private readonly ManualClock _clock = new();
    private readonly List<JsonElement> _posts = [];
    private readonly Queue<Action> _waiting = [];
    private readonly DeviceProfileStore _profiles;
    private readonly ActivityLog _log;
    private readonly ActivityDevices _devices;
    private readonly ActivityPage _page;

    public ActivityPageTests()
    {
        _profiles = new(Path.Combine(_folder, "devices.json"));
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true });
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        _profiles.Save(new DeviceProfile(Blue, "Phone blue") { Approved = true });
        _log = new(_clock);
        _devices = new(_profiles);
        _page = new(_log, _devices, _waiting.Enqueue, json => _posts.Add(JsonDocument.Parse(json).RootElement));
    }

    public void Dispose()
    {
        _page.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData("""{"action":"activityPage","enabled":true}""", ActivityAction.Open)]
    [InlineData("""{"action":"filterActivity"}""", ActivityAction.Filter)]
    [InlineData("""{"action":"filterActivity","kind":"Files","device":2}""", ActivityAction.Filter)]
    [InlineData("""{"action":"clearActivity"}""", ActivityAction.Clear)]
    public void ReadsKnownCommands(string json, ActivityAction action) => Assert.Equal(action, ActivityCommand.Parse(json)?.Action);

    [Theory]
    [InlineData("""{"action":"activityPage"}""")]
    [InlineData("""{"action":"filterActivity","kind":"Nothing"}""")]
    [InlineData("""{"action":"filterActivity","kind":2}""")]
    [InlineData("""{"action":"filterActivity","kind":"2"}""")]
    [InlineData("""{"action":"filterActivity","kind":"Files, Control"}""")]
    [InlineData("""{"action":"filterActivity","kind":""}""")]
    [InlineData("""{"action":"filterActivity","device":"pc:a"}""")]
    [InlineData("""{"action":"files"}""")]
    [InlineData("null")]
    [InlineData("[")]
    public void RefusesOtherCommands(string json) => Assert.Null(ActivityCommand.Parse(json));

    [Fact]
    public void NothingIsSentWhileThePageIsClosed()
    {
        Add(ActivityEvent.Connected, Desk);
        Assert.Empty(Run());
        Open();
        Assert.Single(Run());
        _page.Handle(new(ActivityAction.Open));
        Add(ActivityEvent.Disconnected, Desk);
        Assert.Empty(Run());
    }

    [Fact]
    public void ManyChangesAreSentOnce()
    {
        Open();
        Run();
        for (var round = 0; round < 20; round++) Add(ActivityEvent.Paired, Desk);
        Assert.Equal(20, Run().Single().GetProperty("entries").GetArrayLength());
    }

    [Fact]
    public void AnEntryHasTheKeyAndTheValuesOfItsSentence()
    {
        _log.Add(new(ActivityEvent.FilesArrived, _devices.Of(Desk)) { Files = 1, Bytes = 5 });
        _log.Add(new(ActivityEvent.FilesArrived, _devices.Of(Desk)) { Files = 3 });
        _log.Add(new(ActivityEvent.PermissionOn, _devices.Of(Desk)) { Permission = DevicePermission.SendsFiles });
        _log.Add(new(ActivityEvent.LinkMade));
        _log.Add(new(ActivityEvent.LinkMade) { Files = 2 });
        Open();
        var entries = Run().Single().GetProperty("entries").EnumerateArray().ToList();
        Assert.Equal(["activity.LinkMade", "activity.LinkMade.text", "activity.PermissionOn", "activity.FilesArrived", "activity.FilesArrived.one"],
            entries.Select(entry => entry.GetProperty("text").GetString()));
        Assert.Equal(["Files", "Files", "Permissions", "Files", "Files"], entries.Select(entry => entry.GetProperty("kind").GetString()));
        Assert.Equal("tile.sendsFiles", entries[2].GetProperty("permission").GetString());
        Assert.Equal(5, entries[4].GetProperty("bytes").GetInt64());
        Assert.Equal("Desk", entries[4].GetProperty("name").GetString());
        Assert.Equal(DateTimeOffset.UnixEpoch, entries[4].GetProperty("time").GetDateTimeOffset());
    }

    [Fact]
    public void NoAddressReachesThePage()
    {
        foreach (var address in new[] { Desk, Phone, Blue }) Add(ActivityEvent.Connected, address);
        _profiles.Update("DD:EE:FF", _ => new DeviceProfile("DD:EE:FF", "DD:EE:FF").Approve());
        Add(ActivityEvent.Connected, "DD:EE:FF");
        Open();
        var sent = Run().Single().GetRawText();
        foreach (var address in new[] { "0123456789", "phone-id", Blue, "DD:EE:FF" }) Assert.DoesNotContain(address, sent);
    }

    [Fact]
    public void FiltersByDeviceAndByKind()
    {
        Add(ActivityEvent.Connected, Desk);
        Add(ActivityEvent.Connected, Phone);
        Add(ActivityEvent.LockSent, Desk);
        _log.Add(new(ActivityEvent.LinkMade));
        Open();
        var devices = Run().Single().GetProperty("devices").EnumerateArray().ToList();
        Assert.Equal(["Desk", "Phone"], devices.Select(device => device.GetProperty("name").GetString()));
        var desk = devices[0].GetProperty("number").GetInt32();

        _page.Handle(new(ActivityAction.Filter, Device: desk));
        Assert.Equal(["activity.LockSent", "activity.Connected"], Shown());
        _page.Handle(new(ActivityAction.Filter, Kind: ActivityKind.Managing, Device: desk));
        Assert.Equal(["activity.LockSent"], Shown());
        _page.Handle(new(ActivityAction.Filter, Kind: ActivityKind.Connections));
        Assert.Equal(["activity.Connected", "activity.Connected"], Shown());
        _page.Handle(new(ActivityAction.Filter, Kind: ActivityKind.Permissions));
        var none = Run().Single();
        Assert.Equal(0, none.GetProperty("entries").GetArrayLength());
        Assert.True(none.GetProperty("hasEntries").GetBoolean());
        Assert.Equal(2, none.GetProperty("devices").GetArrayLength());
        Assert.Equal("Permissions", none.GetProperty("kind").GetString());

        Open();
        var all = Run().Single();
        Assert.Equal(4, all.GetProperty("entries").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, all.GetProperty("kind").ValueKind);
    }

    [Fact]
    public void AFilterForADeviceWithoutEntriesShowsAll()
    {
        Add(ActivityEvent.Connected, Desk);
        Open();
        Run();
        _page.Handle(new(ActivityAction.Filter, Device: 77));
        var sent = Run().Single();
        Assert.Equal(1, sent.GetProperty("entries").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, sent.GetProperty("device").ValueKind);
    }

    [Fact]
    public void AJoinedDeviceIsOneChoice()
    {
        Add(ActivityEvent.Connected, Blue);
        Add(ActivityEvent.Connected, Phone);
        _profiles.Join(Phone, Blue);
        Open();
        var device = Run().Single().GetProperty("devices").EnumerateArray().Single();
        Assert.Equal("Phone", device.GetProperty("name").GetString());
        _page.Handle(new(ActivityAction.Filter, Device: device.GetProperty("number").GetInt32()));
        Assert.Equal(2, Shown().Count);
    }

    [Fact]
    public void AChosenPartStaysChosenWhenItsDeviceIsJoined()
    {
        Add(ActivityEvent.Connected, Desk);
        Add(ActivityEvent.Connected, Blue);
        Add(ActivityEvent.Connected, Phone);
        Open();
        Run();
        _page.Handle(new(ActivityAction.Filter, Device: _devices.Of(Blue).Number));
        Run();
        var phone = _devices.Of(Phone).Number;
        _profiles.Join(Phone, Blue);
        Add(ActivityEvent.LockSent, Phone);
        var sent = Run().Single();
        Assert.Equal(phone, sent.GetProperty("device").GetInt32());
        Assert.Equal(3, sent.GetProperty("entries").GetArrayLength());
    }

    [Fact]
    public void DevicesWithTheSameNameAreNumbered()
    {
        _profiles.Save(new DeviceProfile("pc:a", "desk") { Approved = true });
        _profiles.Save(new DeviceProfile("pc:b", "b") { Approved = true });
        _profiles.Save(new DeviceProfile("pc:c", "c") { Approved = true });
        foreach (var address in new[] { Desk, Phone, "pc:a", "pc:b", "pc:c" }) Add(ActivityEvent.Connected, address);
        Open();
        Assert.Equal([("", 1), ("", 2), ("Desk", 1), ("desk", 2), ("Phone", null)], Run().Single().GetProperty("devices").EnumerateArray()
            .Select(device => (device.GetProperty("name").GetString()!, device.GetProperty("same").ValueKind == JsonValueKind.Null ? (int?)null : device.GetProperty("same").GetInt32())));
    }

    [Fact]
    public void ClearingIsConfirmed()
    {
        Add(ActivityEvent.Connected, Desk);
        Open();
        Run();
        _page.Handle(new(ActivityAction.Clear));
        var sent = Run();
        Assert.Equal(["activityCleared", "activity"], sent.Select(post => post.GetProperty("type").GetString()).OrderByDescending(type => type));
        Assert.False(sent.Single(post => post.GetProperty("type").GetString() == "activity").GetProperty("hasEntries").GetBoolean());
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void EverySentenceAndKindHasATextInBothLanguages()
    {
        string[] forms = ["", ".one"];
        var needsFiles = Enum.GetValues<ActivityEvent>().Where(what => what.ToString().StartsWith("Files", StringComparison.Ordinal)).ToList();
        var keys = Enum.GetValues<ActivityEvent>().Select(what => $"activity.{what}")
            .Concat(needsFiles.SelectMany(what => forms.Select(form => $"activity.{what}{form}"))).Append("activity.LinkMade.one").Append("activity.LinkMade.text")
            .Concat(Enum.GetValues<ActivityKind>().Select(kind => $"activity.kind.{kind}"))
            .Concat(Enum.GetValues<DevicePermission>().Select(UiActivityEntry.LabelOf)).Distinct().ToList();
        foreach (var language in Texts.Languages) Assert.All(keys, key => Assert.NotEmpty(Texts.For(language)[key]));
        Assert.Equal(Texts.For("en").Entries.Keys.Order(), Texts.For("vi").Entries.Keys.Order());
        Assert.All(Texts.For("en").Entries.Where(entry => entry.Key.StartsWith("activity.", StringComparison.Ordinal)),
            entry => Assert.Equal(Places(entry.Value), Places(Texts.For("vi")[entry.Key])));
        Assert.False(Texts.For("en").Entries.ContainsKey("planned.activity"));

        static IEnumerable<string> Places(string text) => Regex.Matches(text, @"\{\d\}").Select(match => match.Value).Distinct().Order();
    }

    [Fact]
    public void TheAppListsWhatHappensAndOnlyWhileThePageIsOpen()
    {
        var name = $"T{Guid.NewGuid():N}"[..20];
        var posts = new List<JsonElement>();
        var host = new AppHost(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", name]));
        try
        {
            using var bridge = new UiBridge(host, json => posts.Add(JsonDocument.Parse(json).RootElement), _ => { }, _ => { });
            UiThread.Receive(bridge, """{"action":"ready"}""");
            host.Profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true });
            UiThread.Pump();
            Assert.DoesNotContain(posts, IsActivity);
            UiThread.Receive(bridge, """{"action":"activityPage","enabled":true}""");
            UiThread.Pump();
            Assert.Equal("activity.Paired", posts.Last(IsActivity).GetProperty("entries")[0].GetProperty("text").GetString());
            UiThread.Receive(bridge, """{"action":"revoke","address":"pc:0123456789"}""");
            Assert.True(UiThread.Until(() => host.Activity.Entries.Count == 2, 5000));
            UiThread.Receive(bridge, """{"action":"clearActivity"}""");
            UiThread.Pump();
            Assert.False(posts.Last(IsActivity).GetProperty("hasEntries").GetBoolean());
        }
        finally
        {
            host.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{name}", throwOnMissingSubKey: false);
            if (Directory.Exists(host.Instance.DataFolder)) Directory.Delete(host.Instance.DataFolder, recursive: true);
        }

        static bool IsActivity(JsonElement post) => post.GetProperty("type").GetString() == "activity";
    }

    private void Add(ActivityEvent what, string address) => _log.Add(new(what, _devices.Of(address)));

    private void Open() => _page.Handle(new(ActivityAction.Open, Enabled: true));

    private List<string?> Shown() => Run().Single().GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("text").GetString()).ToList();

    private List<JsonElement> Run()
    {
        _posts.Clear();
        while (_waiting.TryDequeue(out var action)) action();
        return [.. _posts];
    }
}
