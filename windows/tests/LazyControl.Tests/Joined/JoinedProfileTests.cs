using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Joined;

public sealed class JoinedProfileTests : IDisposable
{
    private const string Blue = "AA:BB";
    private const string Net = "pc:tab";
    private const string BlueEntry = """{"Address":"AA:BB","Name":"SM-X710","Approved":true,"Width":2000,"Height":1200}""";
    private readonly TestFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(Blue, Net)]
    [InlineData(Net, Blue)]
    public void JoiningIsKeptAndGrantsNothing(string first, string second)
    {
        var profiles = Two();
        var blue = profiles.For(Blue)!;
        var net = profiles.For(Net)!;
        Assert.True(profiles.Join(first, second));
        foreach (var store in new[] { profiles, _folder.Profiles() })
        {
            Assert.Equal(Saved(blue), Saved(store.For(Blue)!));
            Assert.Equal(Saved(net), Saved(store.For(Net)! with { Join = null }));
            var device = store.DeviceOf(Blue)!;
            Assert.True(device is { IsJoined: true, Name: "Tab", Way: DeviceWay.Automatic, Address: Net });
            Assert.Equal((Blue, Net), (device.Bluetooth!.Address, device.Network!.Address));
            Assert.Equal(device, store.DeviceOf(Net));
            Assert.Single(store.Devices());
            Assert.False(store.IsIncomplete);
        }
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(ScreenEdge.Left, null, ScreenEdge.Left)]
    [InlineData(null, ScreenEdge.Right, ScreenEdge.Right)]
    [InlineData(ScreenEdge.Left, ScreenEdge.Right, ScreenEdge.Right)]
    public void OnePositionStaysAndTheNetworkGoesFirst(ScreenEdge? blue, ScreenEdge? net, ScreenEdge? expected)
    {
        var profiles = Two(blue, net);
        Assert.True(profiles.Join(Blue, Net));
        Assert.Equal(expected, profiles.DeviceOf(Blue)!.Part(Blue)!.Edge);
        Assert.Equal(expected, profiles.DeviceOf(Blue)!.Part(Net)!.Edge);
        Assert.Equal(expected is null ? null : Net, new[] { ScreenEdge.Left, ScreenEdge.Right }.Select(edge => profiles.At("One", edge)?.Address).SingleOrDefault(address => address is not null));
        Assert.True(profiles.Separate(Blue));
        var saved = _folder.Profiles();
        Assert.Equal((null, expected), (saved.For(Blue)!.Edge, saved.For(Net)!.Edge));
        Assert.Equal(2, saved.Devices().Count);
        Assert.True(saved.For(Blue) is { Approved: true, IsCalibrated: true });
        Assert.True(saved.For(Net) is { Approved: true, SendsFiles: true });
    }

    [Fact]
    public void OnlyApprovedEntriesOfTheTwoKindsAreJoinedOnce()
    {
        var profiles = Two();
        profiles.Save(new DeviceProfile("CC:DD", "Other") { Approved = true });
        profiles.Save(new DeviceProfile("EE:FF", "New"));
        profiles.Save(new DeviceProfile("pc:other", "Other") { Approved = true, Kind = DeviceKind.Phone });
        profiles.Save(new DeviceProfile("pc:new", "New") { Kind = DeviceKind.Phone });
        profiles.Save(new DeviceProfile("pc:desk", "Desk") { Approved = true });
        foreach (var (one, other) in new[] { (Blue, "CC:DD"), (Net, "pc:other"), (Blue, "pc:new"), ("EE:FF", Net), (Blue, "pc:desk"), (Blue, Blue), (Blue, "pc:none") })
            Assert.False(profiles.Join(one, other));
        Assert.True(profiles.Join(Blue, Net));
        Assert.False(profiles.Join(Blue, "pc:other"));
        Assert.False(profiles.Join("CC:DD", Net));
        Assert.False(profiles.Join(Blue, Net));
        Assert.True(profiles.Join("CC:DD", "pc:other"));
        Assert.False(profiles.Separate("pc:desk"));
    }

    [Fact]
    public void CandidatesAreOfTheOtherKindWithTheSameNameFirst()
    {
        var profiles = _folder.Profiles();
        profiles.Save(new DeviceProfile(Blue, "Tab") { Approved = true });
        profiles.Save(new DeviceProfile("CC:DD", "Alpha") { Approved = true });
        profiles.Save(new DeviceProfile("pc:1", "Beta") { Approved = true, Kind = DeviceKind.Phone });
        profiles.Save(new DeviceProfile("pc:2", "alpha") { Approved = true, Kind = DeviceKind.Phone });
        profiles.Save(new DeviceProfile("pc:3", "tab") { Approved = true, Kind = DeviceKind.Phone });
        profiles.Save(new DeviceProfile("pc:4", "Tab") { Kind = DeviceKind.Phone });
        profiles.Save(new DeviceProfile("pc:5", "Tab") { Approved = true });
        Assert.Equal(["pc:3", "pc:2", "pc:1"], profiles.CandidatesFor(Blue).Select(profile => profile.Address));
        Assert.Equal(["CC:DD", Blue], profiles.CandidatesFor("pc:2").Select(profile => profile.Address));
        Assert.Empty(profiles.CandidatesFor("pc:4"));
        Assert.Empty(profiles.CandidatesFor("pc:5"));
        Assert.Empty(profiles.CandidatesFor("pc:none"));
        profiles.Join(Blue, "pc:1");
        Assert.Empty(profiles.CandidatesFor(Blue));
        Assert.Equal(["pc:2", "pc:3"], profiles.CandidatesFor("CC:DD").Select(profile => profile.Address));
    }

    [Theory]
    [InlineData(Blue)]
    [InlineData(Net)]
    public void RemovingAJoinedDeviceRemovesBothPartsInOneWrite(string address)
    {
        var profiles = Two(ScreenEdge.Left);
        profiles.Join(Blue, Net);
        var writes = 0;
        profiles.Changed += () => writes++;
        Assert.True(Apply(profiles, "{\"action\":\"revoke\",\"address\":\"" + address + "\"}"));
        Assert.Equal(1, writes);
        foreach (var store in new[] { profiles, _folder.Profiles() })
        {
            Assert.True(store.For(Blue) is { Approved: false, IsCalibrated: false, Edge: null, Join: null });
            Assert.True(store.For(Net) is { Approved: false, SendsFiles: false, Edge: null, Join: null });
            Assert.False(store.IsIncomplete);
        }
    }

    [Fact]
    public void RemovingADeviceThatIsNotJoinedKeepsItsCalibrationAsToday()
    {
        var profiles = Two();
        Assert.True(Apply(profiles, """{"action":"revoke","address":"AA:BB"}"""));
        Assert.True(profiles.For(Blue) is { Approved: false, IsCalibrated: true });
        Assert.True(profiles.For(Net)!.Approved);
    }

    [Fact]
    public void ThePageJoinsSetsTheWayPlacesAndSeparates()
    {
        var profiles = Two();
        Assert.False(Apply(profiles, """{"action":"way","address":"AA:BB","way":"Network"}"""));
        Assert.False(Apply(profiles, """{"action":"join","address":"AA:BB"}"""));
        Assert.True(Apply(profiles, """{"action":"join","address":"AA:BB","with":"pc:tab"}"""));
        Assert.True(Apply(profiles, """{"action":"way","address":"AA:BB","way":"Network"}"""));
        Assert.Equal(DeviceWay.Network, _folder.Profiles().DeviceOf(Net)!.Way);
        Assert.False(Apply(profiles, """{"action":"way","address":"AA:BB"}"""));
        Assert.True(Apply(profiles, """{"action":"place","address":"AA:BB","monitor":"One","edge":"Right"}"""));
        Assert.Equal((null, ScreenEdge.Right), (profiles.For(Blue)!.Edge, profiles.For(Net)!.Edge));
        Assert.True(Apply(profiles, """{"action":"unplace","address":"AA:BB"}"""));
        Assert.Null(profiles.For(Net)!.Edge);
        Assert.True(Apply(profiles, """{"action":"swapCtrlCmd","address":"AA:BB","enabled":true}"""));
        Assert.True(profiles.For(Blue)!.SwapCtrlCmd);
        Assert.True(Apply(profiles, """{"action":"separate","address":"pc:tab"}"""));
        Assert.False(Apply(profiles, """{"action":"separate","address":"pc:tab"}"""));
        Assert.Null(UiCommand.Parse("""{"action":"way","address":"AA:BB","way":"Cable"}"""));
        Assert.Null(UiCommand.Parse("""{"action":"way","address":"AA:BB","way":1}"""));
    }

    [Theory]
    [InlineData(Blue)]
    [InlineData(Net)]
    public void APartThatIsRevokedAloneEndsTheJoin(string address)
    {
        var profiles = Two();
        profiles.Join(Blue, Net);
        profiles.Update(address, saved => saved!.Revoked());
        Assert.Equal(2, profiles.Devices().Count);
        Assert.Equal(2, _folder.Profiles().Devices().Count);
        Assert.False(_folder.Profiles().IsIncomplete);
        profiles.Update(address, saved => saved!.Approve());
        Assert.False(profiles.DeviceOf(address)!.IsJoined);
    }

    [Fact]
    public void APhoneThatTurnsOutToBeAPcEndsTheJoin()
    {
        var profiles = Two();
        profiles.Join(Blue, Net);
        profiles.Update(Net, saved => saved! with { Kind = DeviceKind.Pc });
        Assert.False(profiles.DeviceOf(Blue)!.IsJoined);
        Assert.False(_folder.Profiles().IsIncomplete);
    }

    [Fact]
    public void AnUpdateOfAPartKeepsTheJoin()
    {
        var profiles = Two();
        profiles.Join(Blue, Net);
        profiles.Update(Net, saved => saved!.PairedAt("Tab S9", "10.0.0.2:1"));
        profiles.Update(Blue, saved => saved!.Rotated());
        Assert.True(_folder.Profiles().DeviceOf(Blue) is { IsJoined: true, Name: "Tab S9", Bluetooth.Width: 1200 });
    }

    [Theory]
    [InlineData("""{"With":"XX:YY","Way":"Automatic"}""")]
    [InlineData("""{"With":"pc:tab","Way":"Automatic"}""")]
    [InlineData("""{"With":"pc:two","Way":"Automatic"}""")]
    [InlineData("""{"With":"EE:FF","Way":"Automatic"}""")]
    [InlineData("""{"With":"AA:BB","Way":"Cable"}""")]
    [InlineData("""{"With":"AA:BB","Way":1}""")]
    [InlineData("""{"With":"AA:BB","Way":"1"}""")]
    [InlineData("""{"With":"AA:BB"}""")]
    [InlineData("""{"With":7,"Way":"Automatic"}""")]
    [InlineData("""{"With":"\ud800","Way":"Automatic"}""")]
    [InlineData("""{"With":null,"Way":null}""")]
    [InlineData("""{}""")]
    [InlineData("""[]""")]
    [InlineData("7")]
    public void AWrongJoinIsDroppedAndTheDevicesStay(string join)
    {
        var profiles = Load($$"""
            [{{BlueEntry}},{"Address":"EE:FF","Name":"New"},{{NetEntry("pc:tab", join)}},{"Address":"pc:two","Name":"Two","Kind":"phone","Approved":true}]
            """);
        Assert.Equal(4, profiles.Devices().Count);
        Assert.True(profiles.For(Net) is { Approved: true, SendsFiles: true, Edge: ScreenEdge.Left, Join: null });
        Assert.True(profiles.For(Blue) is { Approved: true, IsCalibrated: true });
        Assert.True(profiles.IsIncomplete);
        Assert.True(File.Exists(Path.Combine(_folder.Path, "devices.json.bad")));
    }

    [Fact]
    public void APartInTwoJoinsIsInNone()
    {
        const string Join = """{"With":"AA:BB","Way":"Automatic"}""";
        var profiles = Load($"[{BlueEntry},{NetEntry("pc:tab", Join)},{NetEntry("pc:two", Join)}]");
        Assert.Equal(3, profiles.Devices().Count);
        Assert.True(profiles.IsIncomplete);
    }

    [Fact]
    public void AJoinWithoutItsApprovalOrOnTheWrongPartIsDropped()
    {
        var profiles = Load("""
            [{"Address":"AA:BB","Name":"Blue","Approved":true,"Join":{"With":"pc:tab","Way":"Automatic"}},
             {"Address":"pc:tab","Name":"Tab","Kind":"phone","Approved":true},
             {"Address":"CC:DD","Name":"Two","Approved":true},
             {"Address":"pc:two","Name":"Two","Kind":"phone","Join":{"With":"CC:DD","Way":"Automatic"}}]
            """);
        Assert.Equal(4, profiles.Devices().Count);
        Assert.All(profiles.All(), profile => Assert.Null(profile.Join));
        Assert.True(profiles.IsIncomplete);
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"Join\":null")]
    public void AnOldFileLoadsAndIsWrittenWithoutAJoin(string join)
    {
        var profiles = Load("[" + BlueEntry + ",{\"Address\":\"pc:tab\",\"Name\":\"Tab\",\"Kind\":\"phone\",\"Approved\":true" + join + "}]");
        Assert.False(profiles.IsIncomplete);
        profiles.Update(Net, saved => saved!.WithSpeed(2));
        Assert.DoesNotContain("Join", File.ReadAllText(Path.Combine(_folder.Path, "devices.json")));
        Assert.False(File.Exists(Path.Combine(_folder.Path, "devices.json.tmp")));
    }

    [Fact]
    public void AFileWithTwoPositionsOfAJoinedDeviceKeepsTheOneOfTheNetwork()
    {
        const string Placed = """{"Address":"AA:BB","Name":"Blue","Approved":true,"Monitor":"One","Edge":"Right"}""";
        var profiles = Load($"[{Placed},{NetEntry("pc:tab", """{"With":"AA:BB","Way":"Bluetooth"}""")}]");
        Assert.True(profiles.DeviceOf(Blue) is { IsJoined: true, Way: DeviceWay.Bluetooth });
        Assert.Equal((null, ScreenEdge.Left), (profiles.For(Blue)!.Edge, profiles.For(Net)!.Edge));
        Assert.Null(profiles.At("One", ScreenEdge.Right));
    }

    [Fact]
    public void APlaceTakenByAnotherDeviceIsLostByTheJoinedOne()
    {
        var profiles = Two(net: ScreenEdge.Left);
        profiles.Join(Blue, Net);
        profiles.Save(new DeviceProfile("CC:DD", "Other") { Approved = true, Monitor = "One", Edge = ScreenEdge.Left });
        Assert.True(profiles.DeviceOf(Blue) is { IsJoined: true, Network.Edge: null });
        Assert.Equal("CC:DD", profiles.At("One", ScreenEdge.Left)!.Address);
    }

    [Theory]
    [InlineData(DeviceWay.Automatic, true, true, false, Blue, Blue)]
    [InlineData(DeviceWay.Automatic, true, true, true, Blue, Blue)]
    [InlineData(DeviceWay.Automatic, true, false, true, Net, Net)]
    [InlineData(DeviceWay.Automatic, true, false, false, Blue, Net)]
    [InlineData(DeviceWay.Automatic, false, true, true, Net, Net)]
    [InlineData(DeviceWay.Automatic, false, true, false, Net, Net)]
    [InlineData(DeviceWay.Automatic, false, false, false, Net, Net)]
    [InlineData(DeviceWay.Bluetooth, false, false, true, Blue, Blue)]
    [InlineData(DeviceWay.Network, true, true, false, Net, Net)]
    public void TheWayIsChosen(DeviceWay way, bool isConnected, bool isCalibrated, bool isReady, string expected, string atEdge)
    {
        var profiles = Two(ScreenEdge.Left, isCalibrated: isCalibrated);
        profiles.Join(Blue, Net);
        profiles.SetWay(Net, way);
        var device = profiles.DeviceOf(Net)!;
        var part = device.PartToEnter(address => address == Blue && isConnected, address => address == Net && isReady);
        Assert.True(part is { Name: "Tab", Monitor: "One", Edge: ScreenEdge.Left });
        Assert.Equal(expected, part.Address);
        Assert.Equal(atEdge, device.PartAtEdge(address => address == Blue && isConnected).Address);
    }

    private DeviceProfileStore Two(ScreenEdge? blue = null, ScreenEdge? net = null, bool isCalibrated = true)
    {
        var profiles = _folder.Profiles();
        profiles.Save(new DeviceProfile(Blue, "SM-X710")
        {
            Approved = true, Width = isCalibrated ? 2000 : 0, Height = isCalibrated ? 1200 : 0, Monitor = blue is null ? null : "One", Edge = blue
        });
        profiles.Save(new DeviceProfile(Net, "Tab")
        {
            Approved = true, Kind = DeviceKind.Phone, SendsFiles = true, Monitor = net is null ? null : "One", Edge = net
        });
        return profiles;
    }

    private static string Saved(DeviceProfile profile) => System.Text.Json.JsonSerializer.Serialize(profile);

    private static bool Apply(DeviceProfileStore profiles, string json) =>
        new DeviceCommands(profiles, () => new([new("One", 0, 0, 1920, 1080)]), _ => null).Apply(UiCommand.Parse(json)!);

    private static string NetEntry(string address, string join) =>
        "{\"Address\":\"" + address + "\",\"Name\":\"Tab\",\"Kind\":\"phone\",\"Approved\":true,\"SendsFiles\":true,\"Monitor\":\"One\",\"Edge\":\"Left\",\"Join\":" + join + "}";

    private DeviceProfileStore Load(string json)
    {
        File.WriteAllText(Path.Combine(_folder.Path, "devices.json"), json);
        return _folder.Profiles();
    }
}
