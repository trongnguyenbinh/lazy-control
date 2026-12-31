using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class DeviceCommandsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}.json");
    private readonly DeviceProfileStore _profiles;
    private readonly DeviceCommands _commands;

    public DeviceCommandsTests()
    {
        _profiles = new DeviceProfileStore(_path);
        _profiles.Save(new DeviceProfile("01", "iPad") { Approved = true });
        var layout = new ScreenLayout([new("A", 0, 0, 1920, 1080), new("B", 1920, 0, 3840, 1080)]);
        _commands = new DeviceCommands(_profiles, () => layout, address => address == "02" ? "Pixel" : null);
    }

    public void Dispose() => File.Delete(_path);

    private bool Send(string json) => UiCommand.Parse(json) is { } command && _commands.Apply(command);

    [Fact]
    public void Connected_device_can_be_approved()
    {
        Assert.True(Send("""{"action":"approve","address":"02"}"""));
        Assert.True(_profiles.For("02")!.Approved);
        Assert.Equal("Pixel", _profiles.For("02")!.Name);
    }

    [Fact]
    public void Device_is_placed_and_removed()
    {
        Assert.True(Send("""{"action":"place","address":"01","monitor":"B","edge":"Right"}"""));
        Assert.Equal("01", _profiles.At("B", ScreenEdge.Right)!.Address);

        Assert.True(Send("""{"action":"unplace","address":"01"}"""));
        Assert.Null(_profiles.At("B", ScreenEdge.Right));
    }

    [Fact]
    public void Permission_can_be_taken_back()
    {
        Send("""{"action":"place","address":"01","monitor":"B","edge":"Right"}""");

        Assert.True(Send("""{"action":"revoke","address":"01"}"""));

        Assert.False(_profiles.For("01")!.Approved);
        Assert.Null(_profiles.At("B", ScreenEdge.Right));
    }

    [Fact]
    public void Settings_are_saved()
    {
        Assert.True(Send("""{"action":"speed","address":"01","speed":1.5}"""));
        Assert.True(Send("""{"action":"swapCtrlCmd","address":"01","enabled":true}"""));
        Assert.True(Send("""{"action":"reverseScroll","address":"01","enabled":true}"""));

        var profile = _profiles.For("01")!;
        Assert.Equal((1.5, true, true), (profile.Speed, profile.SwapCtrlCmd, profile.ReverseScroll));
    }

    [Fact]
    public void Pc_permissions_are_set_one_by_one()
    {
        var address = DeviceProfile.PcAddress(new string('A', 64));
        _profiles.Save(new DeviceProfile(address, "Laptop") { Approved = true });

        Assert.True(Send($$"""{"action":"controlsThisPc","address":"{{address}}","enabled":true}"""));
        Assert.True(Send($$"""{"action":"sendsClipboard","address":"{{address}}","enabled":true}"""));
        Assert.True(Send($$"""{"action":"receivesClipboard","address":"{{address}}","enabled":true}"""));
        Assert.True(Send($$"""{"action":"sendsClipboard","address":"{{address}}","enabled":false}"""));

        var profile = _profiles.For(address)!;
        Assert.Equal((true, false, true), (profile.ControlsThisPc, profile.SendsClipboard, profile.ReceivesClipboard));
        Assert.Equal((false, false), (profile.SendsFiles, profile.ReceivesFiles));
        Assert.True(Send($$"""{"action":"sendsFiles","address":"{{address}}","enabled":true}"""));
        Assert.True(Send($$"""{"action":"receivesFiles","address":"{{address}}","enabled":true}"""));
        profile = _profiles.For(address)!;
        Assert.Equal((true, true), (profile.SendsFiles, profile.ReceivesFiles));
        Assert.Equal((false, false), (profile.Revoked().SendsFiles, profile.Revoked().ReceivesFiles));
    }

    [Fact]
    public void A_pc_is_approved_only_by_pairing()
    {
        var address = DeviceProfile.PcAddress(new string('A', 64));
        var commands = new DeviceCommands(_profiles, () => new ScreenLayout([new("A", 0, 0, 1920, 1080)]), _ => "Laptop");

        Assert.False(commands.Apply(UiCommand.Parse($$"""{"action":"approve","address":"{{address}}"}""")!));
        Assert.Null(_profiles.For(address));
    }

    [Fact]
    public void Revoke_from_another_thread_is_not_undone()
    {
        var revoke = new Thread(() => _profiles.Save(new DeviceProfile("01", "iPad")));
        var commands = new DeviceCommands(_profiles, () =>
        {
            revoke.Start();
            revoke.Join(200);
            return new ScreenLayout([new("A", 0, 0, 1920, 1080)]);
        }, _ => null);

        commands.Apply(UiCommand.Parse("""{"action":"place","address":"01","monitor":"A","edge":"Left"}""")!);
        revoke.Join();

        Assert.False(_profiles.For("01")!.Approved);
    }

    [Theory]
    [InlineData("controlsThisPc")]
    [InlineData("sendsClipboard")]
    [InlineData("receivesClipboard")]
    [InlineData("sendsFiles")]
    [InlineData("receivesFiles")]
    [InlineData("managesThisPc")]
    [InlineData("receivesNotices")]
    [InlineData("repliesToNotices")]
    [InlineData("sendsNotices")]
    [InlineData("seesPlaying")]
    public void While_guarded_a_right_can_be_turned_off_but_not_on(string right)
    {
        var address = DeviceProfile.PcAddress(new string('A', 64));
        var none = new DeviceProfile(address, "Phone") { Kind = DeviceKind.Phone, Approved = true };
        _profiles.Save(none);
        var isGuarded = true;
        var commands = new DeviceCommands(_profiles, () => new([]), _ => null, () => isGuarded);
        bool Turn(string on) => commands.Apply(UiCommand.Parse($$"""{"action":"{{right}}","address":"{{address}}","enabled":{{on}}}""")!);

        Assert.False(Turn("true"));
        Assert.Equal(none, _profiles.For(address));
        isGuarded = false;
        Assert.True(Turn("true"));
        Assert.NotEqual(none, _profiles.For(address));
        isGuarded = true;
        Assert.True(Turn("false"));
        Assert.Equal(none, _profiles.For(address));
    }

    [Fact]
    public void While_guarded_no_device_is_approved_or_allowed_again()
    {
        var address = DeviceProfile.PcAddress(new string('A', 64));
        _profiles.Save(new DeviceProfile(address, "Phone") { Kind = DeviceKind.Phone, Approved = true, ControlsThisPc = true, ControlStopped = true });
        var commands = new DeviceCommands(_profiles, () => new([]), _ => "Pixel", () => true);
        bool Apply(string json) => commands.Apply(UiCommand.Parse(json)!);

        Assert.False(Apply("""{"action":"approve","address":"02"}"""));
        Assert.False(Apply($$"""{"action":"allowControl","address":"{{address}}"}"""));
        Assert.Null(_profiles.For("02"));
        Assert.True(_profiles.For(address)!.ControlStopped);
        Assert.True(Apply("""{"action":"speed","address":"01","speed":1.5}"""));
        Assert.True(Apply($$"""{"action":"revoke","address":"{{address}}"}"""));
    }

    [Theory]
    [InlineData("""{"action":"approve","address":"99"}""")]
    [InlineData("""{"action":"place","address":"02","monitor":"A","edge":"Left"}""")]
    [InlineData("""{"action":"place","address":"01","monitor":"A","edge":"Right"}""")]
    [InlineData("""{"action":"place","address":"01","monitor":"missing","edge":"Left"}""")]
    [InlineData("""{"action":"place","address":"01","monitor":"A","edge":9}""")]
    [InlineData("""{"action":"place","address":"01","monitor":"A","edge":"9"}""")]
    [InlineData("""{"action":"speed","address":"01","speed":900}""")]
    [InlineData("""{"action":"speed","address":"01"}""")]
    [InlineData("""{"action":"controlsThisPc","address":"01","enabled":true}""")]
    [InlineData("""{"action":"sendsClipboard","address":"01","enabled":true}""")]
    [InlineData("""{"action":"receivesClipboard","address":"01","enabled":true}""")]
    [InlineData("""{"action":"unknown","address":"01"}""")]
    [InlineData("""{"address":"01"}""")]
    [InlineData("""{"action":"speed","address":null,"speed":1}""")]
    [InlineData("null")]
    [InlineData("{ broken")]
    public void Invalid_command_changes_nothing(string json)
    {
        Assert.False(Send(json));
        Assert.Equal(new DeviceProfile("01", "iPad") { Approved = true }, Assert.Single(_profiles.All()));
    }
}
