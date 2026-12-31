using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class WakeAddressesTests : IDisposable
{
    private const string Desk = "pc:desk";
    private const string First = "0a1b2c3d4e5f";
    private const string Second = "020304050607";
    private readonly TestFolder _folder = new();

    private string FilePath => Path.Combine(_folder.Path, "devices.json");
    private string CopyPath => FilePath + ".bad";

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void KeepsTheAddressesOfAStateInTheFile()
    {
        var profiles = Paired();
        Assert.False(profiles.For(Desk)!.CanWake);
        Assert.True(Learn(profiles, Allowed(First, Second)));
        var loaded = _folder.Profiles();
        Assert.Equal(["0a1b2c3d4e5f", "020304050607"], loaded.For(Desk)!.WakeAddresses);
        Assert.True(loaded.For(Desk)!.CanWake);
        Assert.False(loaded.IsIncomplete);
        Assert.False(File.Exists(CopyPath));
    }

    [Fact]
    public void ANewListReplacesTheOldOne()
    {
        var profiles = Paired();
        Learn(profiles, Allowed(First));
        Assert.True(Learn(profiles, Allowed(Second)));
        Assert.Equal(["020304050607"], _folder.Profiles().For(Desk)!.WakeAddresses);
    }

    [Fact]
    public void AnEmptyListKeepsTheOldOne()
    {
        var profiles = Paired();
        Learn(profiles, Allowed(First));
        Assert.False(Learn(profiles, Allowed()));
        Assert.Equal(["0a1b2c3d4e5f"], profiles.For(Desk)!.WakeAddresses);
    }

    [Fact]
    public void APcThatMayNotBeManagedIsForgotten()
    {
        var profiles = Paired();
        Learn(profiles, Allowed(First));
        Assert.True(Learn(profiles, new ManageState(false)));
        Assert.Empty(_folder.Profiles().For(Desk)!.WakeAddresses);
        Assert.False(profiles.For(Desk)!.CanWake);
    }

    [Fact]
    public void RemovingThePcDeletesTheAddresses()
    {
        var profiles = Paired();
        Learn(profiles, Allowed(First));
        var commands = new DeviceCommands(profiles, () => throw new InvalidOperationException(), _ => null);
        Assert.True(commands.Apply(new() { Action = "revoke", Address = Desk }));
        Assert.Empty(_folder.Profiles().For(Desk)!.WakeAddresses);
    }

    [Fact]
    public void DoesNotWriteTheFileWhenNothingChanged()
    {
        var profiles = Paired();
        Assert.False(Learn(profiles, new ManageState(false)));
        Learn(profiles, Allowed(First, Second));
        File.Delete(FilePath);
        var changes = 0;
        profiles.Changed += () => changes++;
        Assert.False(Learn(profiles, Allowed(First, Second)));
        Assert.False(File.Exists(FilePath));
        Assert.Equal(0, changes);
    }

    [Fact]
    public void LearnsNothingFromAPcThatIsNotApprovedOrFromAPhone()
    {
        Assert.Null(new DeviceProfile(Desk, "Desk").LearnWakeAddresses(Allowed(First)));
        Assert.Null(new DeviceProfile("AA:BB", "Phone") { Approved = true }.LearnWakeAddresses(Allowed(First)));
    }

    [Fact]
    public void LeavesWrongAddressesOutAndKeepsACopy()
    {
        var json = Entry("""["0a1b2c3d4e5f","000000000000","01005e000001","0A1B2C3D4E5F","0a1b",7,123456789012,"\ud800",null,{},"020304050607"]""");
        File.WriteAllText(FilePath, json);
        var profiles = _folder.Profiles();
        Assert.Equal(["0a1b2c3d4e5f", "020304050607"], profiles.For(Desk)!.WakeAddresses);
        Assert.Equal(1.5, profiles.For(Desk)!.Speed);
        Assert.True(profiles.IsIncomplete);
        Assert.Equal(json, File.ReadAllText(CopyPath));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"0a1b2c3d4e5f\"")]
    [InlineData("7")]
    [InlineData("{}")]
    public void KeepsTheDeviceWhenTheListIsNoList(string list)
    {
        File.WriteAllText(FilePath, Entry(list));
        var profiles = _folder.Profiles();
        Assert.Empty(profiles.For(Desk)!.WakeAddresses);
        Assert.Equal("Desk", profiles.For(Desk)!.Name);
        Assert.True(File.Exists(CopyPath));
    }

    [Fact]
    public void ReadsAtMostEightAddresses()
    {
        var addresses = Enumerable.Range(1, 9).Select(number => $"02000000000{number}").ToList();
        File.WriteAllText(FilePath, Entry(JsonSerializer.Serialize(addresses)));
        var read = _folder.Profiles().For(Desk)!.WakeAddresses;
        Assert.Equal(8, read.Count);
        Assert.Equal("020000000008", read[7]);
        Assert.True(File.Exists(CopyPath));
    }

    [Fact]
    public void ReadsAnOlderFile()
    {
        File.WriteAllText(FilePath, """[{"Address":"pc:desk","Name":"Desk","Approved":true,"Speed":1.5}]""");
        var profiles = _folder.Profiles();
        Assert.Empty(profiles.For(Desk)!.WakeAddresses);
        Assert.Equal(1.5, profiles.For(Desk)!.Speed);
        Assert.False(profiles.IsIncomplete);
        Assert.False(File.Exists(CopyPath));
    }

    private static string Entry(string list) =>
        $$"""[{"Address":"pc:desk","Name":"Desk","Approved":true,"Speed":1.5,"WakeAddresses":{{list}}}]""";

    private static ManageState Allowed(params string[] wake) =>
        new(true, CanSleep: true, Locked: false, Ringing: false, Wake: wake);

    private static bool Learn(DeviceProfileStore profiles, ManageState state) =>
        profiles.Update(Desk, saved => saved?.LearnWakeAddresses(state));

    private DeviceProfileStore Paired()
    {
        var profiles = _folder.Profiles();
        profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true });
        return profiles;
    }
}
