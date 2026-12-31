using LazyControl.Core;

namespace LazyControl.Tests.Joined;

public sealed class AwayTests
{
    private static readonly DeviceProfile Blue = new("AA:BB", "Tab");
    private static readonly DeviceProfile Net = new("pc:tab", "Tab") { Kind = DeviceKind.Phone };

    [Theory]
    [InlineData(true, false, true, "", true)]
    [InlineData(true, false, false, "", true)]
    [InlineData(true, false, true, "AA:BB", false)]
    [InlineData(false, true, true, "", true)]
    [InlineData(false, true, false, "", false)]
    [InlineData(false, true, true, "pc:tab", false)]
    [InlineData(true, true, true, "", true)]
    [InlineData(true, true, false, "", true)]
    [InlineData(true, true, false, "AA:BB", false)]
    [InlineData(true, true, true, "pc:tab", false)]
    public void ADeviceIsAwayWhenNoWayConnects(bool hasBluetooth, bool hasNetwork, bool isNetworkOn, string connected, bool isAway) =>
        Assert.Equal(isAway, new KnownDevice(hasBluetooth ? Blue : null, hasNetwork ? Net : null).IsAway(isNetworkOn, address => address == connected));
}
