using System.Buffers.Binary;
using System.Collections.Concurrent;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class ClipboardSharingTests : IDisposable
{
    private const string Desk = "pc:desk", Laptop = "pc:laptop";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}");
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly ClipboardSharing _sharing;
    private readonly ConcurrentQueue<ClipboardContent> _arrived = new();
    private readonly ConcurrentQueue<MessageId> _notices = new();

    public ClipboardSharingTests()
    {
        _profiles = new(Path.Combine(_folder, "devices.json"));
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ReceivesClipboard = true });
        _profiles.Save(new DeviceProfile(Laptop, "Laptop") { Approved = true, SendsClipboard = true });
        _sharing = new(_port, _profiles);
        _sharing.Arrived += (content, _) => _arrived.Enqueue(content);
        _sharing.Notice += notice => _notices.Enqueue(notice.Id);
    }

    public void Dispose()
    {
        _sharing.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task Copied_text_goes_only_to_pcs_that_may_receive()
    {
        _sharing.Copied(ClipboardContent.OfText("xin chào")!);

        await Until(() => !_port.Sent.IsEmpty);
        await Task.Delay(50);
        var (address, type, bytes) = Assert.Single(_port.Sent);
        Assert.Equal((Desk, PcMessageType.Text), (address, type));
        Assert.Equal([0x78, 0x69, 0x6E, 0x20, 0x63, 0x68, 0xC3, 0xA0, 0x6F], bytes);
    }

    [Fact]
    public void Content_is_taken_only_from_pcs_that_may_send()
    {
        _port.Raise(Desk, new(PcMessageType.Text, "a"u8.ToArray()));
        _port.Raise(Laptop, new(PcMessageType.Text, "b"u8.ToArray()));
        _port.Raise("pc:unknown", new(PcMessageType.Text, "c"u8.ToArray()));

        Assert.Equal("b", Assert.Single(_arrived).Text);
    }

    [Fact]
    public async Task While_one_is_sent_only_the_newest_waits()
    {
        var hold = new TaskCompletionSource();
        _port.Hold = hold.Task;
        _sharing.Copied(ClipboardContent.OfText("1")!);
        await Until(() => _port.Started == 1);
        _sharing.Copied(ClipboardContent.OfText("2")!);
        _sharing.Copied(ClipboardContent.OfText("3")!);
        hold.SetResult();

        await Until(() => _port.Sent.Count == 2);
        await Task.Delay(50);
        Assert.Equal(["1"u8.ToArray(), "3"u8.ToArray()], _port.Sent.Select(sent => sent.Bytes));
    }

    [Fact]
    public async Task Waiting_content_is_dropped_when_the_permission_ends()
    {
        var hold = new TaskCompletionSource();
        _port.Hold = hold.Task;
        _sharing.Copied(ClipboardContent.OfText("1")!);
        await Until(() => _port.Started == 1);
        _sharing.Copied(ClipboardContent.OfText("2")!);
        _profiles.Update(Desk, saved => saved! with { ReceivesClipboard = false });
        hold.SetResult();

        await Until(() => _port.Sent.Count == 1);
        await Task.Delay(100);
        Assert.Single(_port.Sent);
        Assert.False(_sharing.HasReceiver);
    }

    [Fact]
    public async Task A_failed_send_does_not_stop_the_next()
    {
        _port.Fail = true;
        _sharing.Copied(ClipboardContent.OfText("1")!);
        await Until(() => _port.Started == 1);
        _port.Fail = false;
        await Task.Delay(50);

        _sharing.Copied(ClipboardContent.OfText("2")!);

        await Until(() => _port.Sent.Count == 1);
    }

    [Fact]
    public void Too_large_text_is_reported_and_not_sent()
    {
        _sharing.Copied(ClipboardContent.OfText(new string('a', 1_048_577))!);

        Assert.Equal(MessageId.ClipboardTooLarge, Assert.Single(_notices));
        Assert.Equal(0, _port.Started);
        Assert.True(ClipboardContent.OfText(new string('a', 1_048_576))!.Fits);
    }

    [Fact]
    public void Broken_content_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => _port.Raise(Laptop, new(PcMessageType.Text, [0xFF, 0xFE])));
        Assert.Throws<InvalidDataException>(() => _port.Raise(Laptop, new(PcMessageType.Text, [])));
        Assert.Throws<InvalidDataException>(() => _port.Raise(Laptop, new(PcMessageType.Picture, [1, 2, 3])));
        Assert.Empty(_arrived);
    }

    [Theory]
    [InlineData(1920, 1080, true)]
    [InlineData(8000, 8000, true)]
    [InlineData(8000, 8001, false)]
    [InlineData(0, 10, false)]
    [InlineData(uint.MaxValue, uint.MaxValue, false)]
    public void A_picture_is_checked_before_it_is_decoded(uint width, uint height, bool isValid) =>
        Assert.Equal(isValid, ClipboardContent.OfPicture(PngHeader(width, height)) is { Fits: true });

    [Fact]
    public void Too_many_pixels_or_bytes_are_reported_and_refused_on_arrival()
    {
        var bytes = PngHeader(10, 10).Concat(new byte[10_485_760]).ToArray();
        _sharing.Copied(ClipboardContent.OfPicture(PngHeader(8000, 8001))!);
        _sharing.Copied(ClipboardContent.OfPicture(bytes)!);

        Assert.Equal([MessageId.ClipboardTooLarge, MessageId.ClipboardTooLarge], _notices);
        Assert.Throws<InvalidDataException>(() => _port.Raise(Laptop, new(PcMessageType.Picture, PngHeader(8000, 8001))));
    }

    [Fact]
    public void A_picture_arrives()
    {
        _port.Raise(Laptop, new(PcMessageType.Picture, PngHeader(10, 10)));

        Assert.Equal(PngHeader(10, 10), Assert.Single(_arrived).Bytes);
    }

    [Fact]
    public async Task A_pc_that_is_not_approved_neither_sends_nor_receives()
    {
        _profiles.Save(new DeviceProfile(Desk, "Desk") { ReceivesClipboard = true, SendsClipboard = true });

        _sharing.Copied(ClipboardContent.OfText("a")!);
        _port.Raise(Desk, new(PcMessageType.Text, "b"u8.ToArray()));
        await Task.Delay(50);

        Assert.Equal(0, _port.Started);
        Assert.Empty(_arrived);
        Assert.False(_sharing.HasReceiver);
    }

    [Fact]
    public void Content_does_not_show_in_its_description() =>
        Assert.Equal("Text, 6 bytes", ClipboardContent.OfText("secret")!.ToString());

    [Theory]
    [InlineData("ExcludeClipboardContentFromMonitorProcessing", 1, false)]
    [InlineData("Clipboard Viewer Ignore", 1, false)]
    [InlineData("LazyControl.Received", 1, false)]
    [InlineData("CanIncludeInClipboardHistory", 0, false)]
    [InlineData("CanUploadToCloudClipboard", 0, false)]
    [InlineData("CanIncludeInClipboardHistory", 1, true)]
    [InlineData("CanUploadToCloudClipboard", 1, true)]
    [InlineData("HTML Format", 0, true)]
    public void Private_content_is_not_shared(string format, int value, bool isShared) =>
        Assert.Equal(isShared, ClipboardFormats.MayShare(name => name == format, _ => BitConverter.GetBytes(value)));

    [Fact]
    public void An_unreadable_mark_counts_as_private() =>
        Assert.False(ClipboardFormats.MayShare(name => name == "CanIncludeInClipboardHistory", _ => null));

    private static byte[] PngHeader(uint width, uint height)
    {
        var png = new byte[33];
        byte[] start = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];
        start.CopyTo(png, 0);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), height);
        return png;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300; i++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }
        Assert.Fail("The condition was not met within 3 s.");
    }

    private sealed class FakePort : IPcPort
    {
        private int _started;

        public volatile Task Hold = Task.CompletedTask;
        public volatile bool Fail;
        public int Started => _started;
        public ConcurrentQueue<(string Address, PcMessageType Type, byte[] Bytes)> Sent { get; } = new();
        public IReadOnlyList<RemoteDevice> Devices => [new(Desk, "Desk"), new(Laptop, "Laptop")];

        public event Action? DevicesChanged
        {
            add { }
            remove { }
        }

        public event Action<string, PcMessage>? Received;
        public OpenFileLink? OpenFiles { get; set; }

        public event Action<string, int>? Connected
        {
            add { }
            remove { }
        }

        public void SetFiles(string address, bool on) => throw new NotSupportedException();

        public async Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default)
        {
            var fail = Fail;
            Interlocked.Increment(ref _started);
            await Hold;
            if (fail) throw new IOException("gone");
            Sent.Enqueue((address, type, content.ToArray()));
        }

        public void SetControl(string address, bool active) => throw new NotSupportedException();

        public void Raise(string address, PcMessage message) => Received?.Invoke(address, message);
    }
}
