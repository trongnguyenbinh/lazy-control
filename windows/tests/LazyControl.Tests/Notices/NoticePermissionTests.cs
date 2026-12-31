using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Notices;

public sealed class NoticePermissionTests : IDisposable
{
    private const string Phone = "pc:phone";
    private const string Blue = "AA:BB";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly DeviceCommands _commands;

    public NoticePermissionTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        _profiles.Save(new DeviceProfile(Blue, "Blue") { Approved = true });
        _commands = new(_profiles, () => throw new InvalidOperationException(), _ => null);
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void AllAreOffAtFirst() => Assert.Equal((false, false, false, false), Of(_profiles.For(Phone)!));

    [Theory]
    [InlineData("receivesNotices")]
    [InlineData("repliesToNotices")]
    [InlineData("sendsNotices")]
    [InlineData("seesPlaying")]
    public void ThePageChangesOneAtATime(string name)
    {
        Assert.True(Apply($$"""{"action":"{{name}}","address":"pc:phone","enabled":true}"""));
        var now = _folder.Profiles().For(Phone)!;
        Assert.Equal((name == "receivesNotices", name == "repliesToNotices", name == "sendsNotices", name == "seesPlaying"), Of(now));
        Assert.True(Apply($$"""{"action":"{{name}}","address":"pc:phone","enabled":false}"""));
        Assert.Equal((false, false, false, false), Of(_profiles.For(Phone)!));
        Assert.False(Apply($$"""{"action":"{{name}}","address":"AA:BB","enabled":true}"""));
        Assert.False(Apply($$"""{"action":"{{name}}","address":"pc:phone"}"""));
    }

    [Fact]
    public void PairingAgainKeepsThemAndRemovingTurnsThemOff()
    {
        _profiles.Update(Phone, AllOn);
        _profiles.Update(Phone, saved => saved!.PairedAt("Phone", "10.0.0.2"));
        Assert.Equal((true, true, true, true), Of(_profiles.For(Phone)!));
        Assert.True(Apply("""{"action":"revoke","address":"pc:phone"}"""));
        Assert.Equal((false, false, false, false), Of(_profiles.For(Phone)!));
        _profiles.Update(Phone, saved => saved!.PairedAt("Phone", "10.0.0.2"));
        Assert.Equal((false, false, false, false), Of(_profiles.For(Phone)!));
    }

    [Fact]
    public void ADeviceThatTurnsIntoAnotherKindLosesThem()
    {
        _profiles.Update(Phone, AllOn);
        _profiles.Update(Phone, saved => saved! with { Kind = DeviceKind.Pc });
        Assert.Equal((false, false, false, false), Of(_profiles.For(Phone)!));
    }

    private static DeviceProfile AllOn(DeviceProfile? saved) => saved!.WithReceivesNotices(true).WithRepliesToNotices(true).WithSendsNotices(true).WithSeesPlaying(true);

    private static (bool, bool, bool, bool) Of(DeviceProfile profile) =>
        (profile.ReceivesNotices, profile.RepliesToNotices, profile.SendsNotices, profile.SeesPlaying);

    private bool Apply(string json) => _commands.Apply(UiCommand.Parse(json)!);
}
