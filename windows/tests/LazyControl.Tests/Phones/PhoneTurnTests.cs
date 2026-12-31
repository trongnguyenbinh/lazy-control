using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class PhoneTurnTests
{
    [Theory]
    [InlineData(DeviceKind.Pc, "pc:z", true)]
    [InlineData(DeviceKind.Pc, "pc:a", false)]
    [InlineData(DeviceKind.Phone, "pc:z", false)]
    [InlineData(DeviceKind.Phone, "pc:a", false)]
    public async Task OnlyAPcWithTheLowerIdentifierGetsItsWayWhenBothEnter(DeviceKind kind, string ownAddress, bool givesWay)
    {
        var port = new FakePort();
        var entrance = new PcEntrance(port);
        port.Connect("pc:m", 4);
        Assert.False(entrance.GivesWayTo("pc:m", kind, ownAddress));
        var entering = entrance.EnterAsync("pc:m", null, 0.5);
        Assert.Equal(givesWay, entrance.GivesWayTo("pc:m", kind, ownAddress));
        port.Receive("pc:m", PcMessageType.EnterReply, [0]);
        Assert.Equal(EnterResult.Refused, await entering);
        Assert.False(entrance.GivesWayTo("pc:m", kind, ownAddress));
    }
}
