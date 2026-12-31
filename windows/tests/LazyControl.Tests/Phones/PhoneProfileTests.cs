using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class PhoneProfileTests : IDisposable
{
    private const string Phone = "pc:phone";
    private const string Desk = "pc:desk";
    private const string AllowedPhone = """[{"Address":"pc:phone","Name":"Phone","Kind":"phone","Approved":true}]""";
    private const string Everything = """
        "Approved":true,"Monitor":"One","Edge":"Left","ControlsThisPc":true,"SendsClipboard":true,"ReceivesClipboard":true,
        "SendsFiles":true,"ReceivesFiles":true,"ManagesThisPc":true,"WakeAddresses":["0a1b2c3d4e5f"]
        """;
    private readonly TestFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void AFileKeepsControlOfThisPcForAPhoneAndGivesItNoWaking()
    {
        var profiles = Load(Entry("pc:phone", "\"Kind\":\"phone\","));
        AssertLimited(profiles.For(Phone)!, keepsItsOwn: true);
        Assert.Equal(Phone, profiles.At("One", ScreenEdge.Left)!.Address);
        Assert.False(profiles.IsIncomplete);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"Kind\":\"pc\",")]
    [InlineData("\"Kind\":\"tablet\",")]
    [InlineData("\"Kind\":7,")]
    [InlineData("\"Kind\":null,")]
    [InlineData("\"Kind\":{},")]
    public void AnotherKindInTheFileIsAPc(string kind)
    {
        var profiles = Load(Entry("pc:desk", kind));
        var desk = profiles.For(Desk)!;
        Assert.False(desk.IsPhone);
        Assert.True(desk is { ControlsThisPc: true, SendsClipboard: true, ReceivesClipboard: true, ManagesThisPc: true, Edge: ScreenEdge.Left, CanWake: true });
        Assert.False(profiles.IsIncomplete);
    }

    [Fact]
    public void APcThatTurnsOutToBeAPhoneLosesTheOtherPermissions()
    {
        var profiles = Load(Entry("pc:phone", ""));
        profiles.Update(Phone, saved => saved! with { Kind = DeviceKind.Phone });
        AssertLimited(profiles.For(Phone)!);
        AssertLimited(_folder.Profiles().For(Phone)!);
        profiles.Update(Phone, saved => saved! with { Kind = DeviceKind.Pc });
        Assert.True(profiles.For(Phone) is { ControlsThisPc: false, ManagesThisPc: false, SendsClipboard: false, Edge: ScreenEdge.Left });
    }

    [Fact]
    public void APhoneThatTurnsOutToBeAPcLosesItsPermissions()
    {
        var profiles = Load(Entry("pc:phone", "\"Kind\":\"phone\","));
        profiles.Update(Phone, saved => saved!.PlacedAt("Two", ScreenEdge.Right));
        profiles.Update(Phone, saved => saved!.Stopped());
        Assert.True(profiles.For(Phone) is { ControlsThisPc: true, ControlStopped: true, SendsClipboard: true, ReceivesClipboard: true, ManagesThisPc: true });
        profiles.Update(Phone, saved => saved! with { Kind = DeviceKind.Pc });
        foreach (var pc in new[] { profiles.For(Phone)!, _folder.Profiles().For(Phone)! })
            Assert.True(pc is { IsPhone: false, Approved: true, SendsClipboard: false, ReceivesClipboard: false, ManagesThisPc: false, ControlsThisPc: false,
                ControlStopped: false, SendsFiles: true, ReceivesFiles: true, Edge: ScreenEdge.Right });
    }

    [Fact]
    public void APhoneTakesAPlaceLikeAnotherDevice()
    {
        var profiles = Load(Entry("pc:desk", ""));
        profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        profiles.Update(Phone, saved => saved!.PlacedAt("One", ScreenEdge.Left));
        Assert.Null(profiles.For(Desk)!.Edge);
        Assert.Equal(Phone, _folder.Profiles().At("One", ScreenEdge.Left)!.Address);
    }

    [Fact]
    public void TheKindOfABluetoothDeviceIsNotUsed()
    {
        var profiles = Load("""[{"Address":"AA:BB","Name":"Tablet","Kind":"phone","Approved":true,"Monitor":"One","Edge":"Left"}]""");
        Assert.True(profiles.For("AA:BB") is { IsPhone: false, Edge: ScreenEdge.Left });
    }

    [Theory]
    [InlineData("\"swapCtrlCmd\",\"enabled\":true")]
    [InlineData("\"place\",\"monitor\":\"Two\",\"edge\":\"Left\"")]
    [InlineData("\"speed\",\"speed\":9")]
    public void ThePageCannotChangeAnythingElseOfAPhone(string action)
    {
        var profiles = Load(AllowedPhone);
        var before = profiles.For(Phone);
        Assert.False(Commands(profiles).Apply(UiCommand.Parse("{\"address\":\"pc:phone\",\"action\":" + action + "}")!));
        Assert.Same(before, profiles.For(Phone));
    }

    [Fact]
    public void ThePageSetsPositionSpeedAndScrollingOfAPhone()
    {
        var profiles = Load(AllowedPhone);
        var commands = Commands(profiles);
        Assert.True(commands.Apply(UiCommand.Parse("""{"address":"pc:phone","action":"place","monitor":"One","edge":"Right"}""")!));
        Assert.True(commands.Apply(UiCommand.Parse("""{"address":"pc:phone","action":"speed","speed":2}""")!));
        Assert.True(commands.Apply(UiCommand.Parse("""{"address":"pc:phone","action":"reverseScroll","enabled":true}""")!));
        Assert.True(_folder.Profiles().For(Phone) is { Monitor: "One", Edge: ScreenEdge.Right, Speed: 2, ReverseScroll: true });
        Assert.True(commands.Apply(UiCommand.Parse("""{"address":"pc:phone","action":"unplace"}""")!));
        Assert.Null(profiles.For(Phone)!.Edge);
    }

    [Fact]
    public void ThePageChangesTheFilePermissionsAndRemovesAPhone()
    {
        var profiles = Load(AllowedPhone);
        var commands = Commands(profiles);
        Assert.True(commands.Apply(UiCommand.Parse("""{"address":"pc:phone","action":"sendsFiles","enabled":true}""")!));
        Assert.True(commands.Apply(UiCommand.Parse("""{"address":"pc:phone","action":"receivesFiles","enabled":true}""")!));
        Assert.True(profiles.For(Phone) is { SendsFiles: true, ReceivesFiles: true });
        Assert.True(commands.Apply(UiCommand.Parse("""{"address":"pc:phone","action":"revoke"}""")!));
        Assert.True(profiles.For(Phone) is { Approved: false, SendsFiles: false, ReceivesFiles: false });
    }

    [Fact]
    public void ThePageChangesClipboardAndManagingOfAPhoneWhichAreOffAtFirst()
    {
        var profiles = Load(AllowedPhone);
        Assert.True(profiles.For(Phone) is { SendsClipboard: false, ReceivesClipboard: false, ManagesThisPc: false });
        var commands = Commands(profiles);
        foreach (var name in new[] { "sendsClipboard", "receivesClipboard", "managesThisPc" })
            Assert.True(commands.Apply(UiCommand.Parse("{\"address\":\"pc:phone\",\"action\":\"" + name + "\",\"enabled\":true}")!));
        Assert.True(_folder.Profiles().For(Phone) is { IsPhone: true, SendsClipboard: true, ReceivesClipboard: true, ManagesThisPc: true, ControlsThisPc: false });
        Assert.True(commands.Apply(UiCommand.Parse("""{"address":"pc:phone","action":"revoke"}""")!));
        Assert.True(profiles.For(Phone) is { SendsClipboard: false, ReceivesClipboard: false, ManagesThisPc: false });
    }

    [Fact]
    public void ControlOfThisPcIsOffAtFirstAndThePageTurnsItOn()
    {
        var profiles = Load(AllowedPhone);
        Assert.True(profiles.For(Phone) is { ControlsThisPc: false, ControlStopped: false, MayControlThisPc: false });
        Assert.False(Apply(profiles, "\"allowControl\""));
        Assert.True(Apply(profiles, "\"controlsThisPc\",\"enabled\":true"));
        Assert.True(_folder.Profiles().For(Phone) is { ControlsThisPc: true, MayControlThisPc: true });
    }

    [Theory]
    [InlineData("\"allowControl\"")]
    [InlineData("\"controlsThisPc\",\"enabled\":true")]
    public void AStopIsStoredUntilThePageAllowsAgain(string action)
    {
        var profiles = Load(AllowedPhone);
        profiles.Update(Phone, saved => saved!.WithControlsThisPc(true));
        Assert.DoesNotContain("ControlStopped", File.ReadAllText(Path.Combine(_folder.Path, "devices.json")));
        profiles.Update(Phone, saved => saved!.Stopped());
        profiles.Update(Phone, saved => saved!.PairedAt("Phone", "192.168.1.9"));
        Assert.True(_folder.Profiles().For(Phone) is { ControlsThisPc: true, ControlStopped: true, MayControlThisPc: false });
        Assert.True(Apply(profiles, action));
        Assert.True(_folder.Profiles().For(Phone) is { ControlsThisPc: true, ControlStopped: false, MayControlThisPc: true });
    }

    [Fact]
    public void APcHasNoStop()
    {
        var profiles = Load(Entry("pc:desk", "\"ControlStopped\":true,"));
        Assert.True(profiles.For(Desk)!.MayControlThisPc);
        Assert.False(Commands(profiles).Apply(UiCommand.Parse("""{"address":"pc:desk","action":"allowControl"}""")!));
    }

    [Theory]
    [InlineData(DeviceKind.Phone, false)]
    [InlineData(DeviceKind.Pc, true)]
    public async Task TheSwitchKeyTellsWhyAPhoneIsNotEntered(DeviceKind kind, bool isEntered)
    {
        var profiles = _folder.Profiles();
        profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = kind });
        var port = new FakePort();
        var notices = new System.Collections.Concurrent.ConcurrentQueue<MessageId>();
        var controller = new SwitchController(new DeviceLinks(new NoLink(), port), profiles, () => new([]), (_, _) => { }, pcs: new PcEntrance(port));
        controller.Notice += notice => notices.Enqueue(notice.Id);
        port.Connect(Phone, 4);
        using var stop = new CancellationTokenSource();
        var running = Task.Run(() => controller.RunAsync(stop.Token));
        controller.Router.Key(0x1D, 0x11, true);
        controller.Router.Key(0x38, 0x12, true);
        controller.Router.Key(0x3A, 0x14, true);
        if (isEntered) Assert.Equal(PcMessageType.Enter, (await port.NextAsync()).Type);
        else
        {
            await Limits.Until(() => notices.Contains(MessageId.NoDevice));
            await port.StaysSilentAsync();
            Assert.Null(controller.Target);
        }
        await stop.CancelAsync();
        await running.WaitAsync(Limits.Wait);
    }

    [Fact]
    public async Task APhoneWithoutItsPermissionGetsNoCommand()
    {
        var profiles = _folder.Profiles();
        profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        var port = new FakePort();
        using var manager = new PcManager(port, profiles, new FakeWake(TimeProvider.System).Sender, TimeProvider.System);
        manager.SetOn(true);
        port.Connect(Phone, 4);
        port.Receive(Phone, PcMessageType.ManageState, """{"allowed":false}""");
        manager.Send(Phone, ManageAction.Mute);
        manager.Send(Phone, ManageAction.ShutDown);
        manager.Wake(Phone);
        await port.StaysSilentAsync();
        Assert.True(manager.For(Phone) is { State.Allowed: false, CanWake: false, IsWaking: false });
        Assert.Empty(port.Controls);
    }

    private static string Entry(string address, string kind) =>
        "[{\"Address\":\"" + address + "\",\"Name\":\"Other\"," + kind + Everything + "}]";

    private static void AssertLimited(DeviceProfile phone, bool keepsItsOwn = false)
    {
        Assert.True(phone is { IsPhone: true, IsPc: true, Approved: true, SendsFiles: true, ReceivesFiles: true });
        Assert.Equal((keepsItsOwn, keepsItsOwn, keepsItsOwn, keepsItsOwn),
            (phone.ControlsThisPc, phone.SendsClipboard, phone.ReceivesClipboard, phone.ManagesThisPc));
        Assert.True(phone is { Monitor: "One", Edge: ScreenEdge.Left, WakeAddresses.Count: 0, CanWake: false });
    }

    private static bool Apply(DeviceProfileStore profiles, string action) =>
        Commands(profiles).Apply(UiCommand.Parse("{\"address\":\"pc:phone\",\"action\":" + action + "}")!);

    private static DeviceCommands Commands(DeviceProfileStore profiles) =>
        new(profiles, () => new([new("One", 0, 0, 1920, 1080)]), _ => null);

    private DeviceProfileStore Load(string json)
    {
        File.WriteAllText(Path.Combine(_folder.Path, "devices.json"), json);
        return _folder.Profiles();
    }

    private sealed class NoLink : IHidLink
    {
        public IReadOnlyList<RemoteDevice> Devices => [];
        public event Action? DevicesChanged { add { } remove { } }
        public Task SendAsync(string address, byte reportId, byte[] report) => Task.CompletedTask;
    }
}
