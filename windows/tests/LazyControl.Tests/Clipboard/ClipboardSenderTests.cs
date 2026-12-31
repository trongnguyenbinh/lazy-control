using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Clipboard;

public sealed class ClipboardSenderTests
{
    [Fact]
    public void ArrivedNamesTheSender()
    {
        using var folder = new TestFolder();
        var profiles = folder.Profiles();
        foreach (var address in new[] { "pc:desk", "pc:laptop" })
            profiles.Save(new DeviceProfile(address, "Other") { Approved = true, SendsClipboard = true });
        var port = new FakePort();
        using var sharing = new ClipboardSharing(port, profiles);
        var arrived = new List<(string?, string)>();
        sharing.Arrived += (content, address) => arrived.Add((content.Text, address));
        port.Receive("pc:laptop", PcMessageType.Text, "one");
        port.Receive("pc:desk", PcMessageType.Text, "two");
        port.Receive("pc:unknown", PcMessageType.Text, "three");
        Assert.Equal([("one", "pc:laptop"), ("two", "pc:desk")], arrived);
    }
}
