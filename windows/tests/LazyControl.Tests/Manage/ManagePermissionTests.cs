using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class ManagePermissionTests : IDisposable
{
    private const string Desk = "pc:desk";
    private const string Phone = "AA:BB";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly DeviceCommands _commands;

    public ManagePermissionTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true });
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true });
        _commands = new(_profiles, () => throw new InvalidOperationException(), _ => null);
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void ThePageChangesThePermissionOfAPc()
    {
        Assert.False(_profiles.For(Desk)!.ManagesThisPc);
        Assert.True(Apply("""{"action":"managesThisPc","address":"pc:desk","enabled":true}"""));
        Assert.True(_profiles.For(Desk)!.ManagesThisPc);
        Assert.True(_folder.Profiles().For(Desk)!.ManagesThisPc);
        Assert.True(Apply("""{"action":"managesThisPc","address":"pc:desk","enabled":false}"""));
        Assert.False(_profiles.For(Desk)!.ManagesThisPc);
    }

    [Fact]
    public void RemovingThePcTurnsThePermissionOff()
    {
        Apply("""{"action":"managesThisPc","address":"pc:desk","enabled":true}""");
        Assert.True(Apply("""{"action":"revoke","address":"pc:desk"}"""));
        Assert.False(_profiles.For(Desk)!.ManagesThisPc);
    }

    [Theory]
    [InlineData("""{"action":"managesThisPc","address":"AA:BB","enabled":true}""")]
    [InlineData("""{"action":"managesThisPc","address":"pc:other","enabled":true}""")]
    [InlineData("""{"action":"managesThisPc","address":"pc:desk"}""")]
    public void RefusesAWrongCommand(string json) => Assert.False(Apply(json));

    [Fact]
    public void TheSliderSendsAValue()
    {
        Assert.Equal(30, UiCommand.Parse("""{"action":"volume","address":"pc:desk","value":30}""")!.Value);
        Assert.Null(UiCommand.Parse("""{"action":"volume","value":"30%"}"""));
    }

    private bool Apply(string json) => _commands.Apply(UiCommand.Parse(json)!);
}
