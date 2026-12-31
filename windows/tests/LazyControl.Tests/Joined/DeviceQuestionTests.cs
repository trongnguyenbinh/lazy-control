using LazyControl.Core;

namespace LazyControl.Tests.Joined;

public sealed class DeviceQuestionTests
{
    private static readonly DeviceProfile Blue = new("AA:BB", "Tab blue") { Approved = true };
    private static readonly DeviceProfile Net = new("pc:tab", "Tab") { Approved = true, Kind = DeviceKind.Phone, Join = new("AA:BB") };

    [Theory]
    [InlineData(DevicePermission.ControlsThisPc)]
    [InlineData(DevicePermission.ManagesThisPc)]
    [InlineData(DevicePermission.ReceivesClipboard)]
    [InlineData(DevicePermission.SendsClipboard)]
    [InlineData(DevicePermission.ReceivesFiles)]
    [InlineData(DevicePermission.SendsFiles)]
    [InlineData(DevicePermission.ReceivesNotices)]
    [InlineData(DevicePermission.RepliesToNotices)]
    [InlineData(DevicePermission.SendsNotices)]
    [InlineData(DevicePermission.SeesPlaying)]
    public void AChangedPermissionIsNamed(DevicePermission permission)
    {
        var before = new DeviceProfile("pc:desk", "Desk");
        var after = permission switch
        {
            DevicePermission.ControlsThisPc => before.WithControlsThisPc(true),
            DevicePermission.ManagesThisPc => before.WithManagesThisPc(true),
            DevicePermission.ReceivesClipboard => before.WithReceivesClipboard(true),
            DevicePermission.SendsClipboard => before.WithSendsClipboard(true),
            DevicePermission.ReceivesFiles => before.WithReceivesFiles(true),
            DevicePermission.SendsFiles => before.WithSendsFiles(true),
            DevicePermission.ReceivesNotices => before.WithReceivesNotices(true),
            DevicePermission.RepliesToNotices => before.WithRepliesToNotices(true),
            DevicePermission.SendsNotices => before.WithSendsNotices(true),
            _ => before.WithSeesPlaying(true)
        };
        Assert.Equal([permission], after.PermissionsChangedSince(before));
        Assert.True(after.Has(permission));
        Assert.False(before.Has(permission));
        Assert.Empty(after.PermissionsChangedSince(after.WithSpeed(2)));
    }

    [Fact]
    public void ADeviceIsApprovedOrConnectedWhenOneOfItsPartsIs()
    {
        var device = new KnownDevice(Blue, Net);
        Assert.True(device.IsConnected(address => address == "AA:BB"));
        Assert.True(device.IsConnected(address => address == "pc:tab"));
        Assert.False(device.IsConnected(address => address == "pc:other"));
        Assert.True(device.IsApproved);
        Assert.False(new KnownDevice(null, Net with { Approved = false }).IsApproved);
        Assert.True(Net.IsJoinedWith("AA:BB"));
        Assert.False(Net.IsJoinedWith("CC:DD"));
        Assert.False(Blue.IsJoinedWith("AA:BB"));
    }

    [Theory]
    [InlineData("Tab", true)]
    [InlineData("tab", false)]
    [InlineData("pc:tab", false)]
    [InlineData("AA:BB", false)]
    public void AnAddressIsNoName(string name, bool hasName) => Assert.Equal(hasName, new KnownDevice(Blue, Net with { Name = name }).HasName);
}
