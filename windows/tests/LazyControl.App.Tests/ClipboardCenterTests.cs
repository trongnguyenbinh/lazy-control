using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class ClipboardCenterTests : IDisposable
{
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly List<string> _calls = [];
    private readonly AppHost _host;

    public ClipboardCenterTests() => _host = new(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]));

    public void Dispose()
    {
        _host.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{_name}", throwOnMissingSubKey: false);
        if (Directory.Exists(_host.Instance.DataFolder)) Directory.Delete(_host.Instance.DataFolder, recursive: true);
    }

    [Fact]
    public void TheSwitchReachesTheSharingAfterTheClipboard()
    {
        using var center = Open();
        center.SetShared(true);
        Assert.True(_host.Pcs.Sharing.IsOn);
        Assert.Equal(["share True, on False", "keep False"], _calls);
        center.SetShared(false);
        Assert.False(_host.Pcs.Sharing.IsOn);
        Assert.Equal("closed", _calls[^1]);
    }

    [Fact]
    public void ASavedSwitchReachesTheSharingAtTheStart()
    {
        using (var earlier = Open()) earlier.SetShared(true);
        _host.Pcs.Sharing.SetOn(false);
        using var center = Open();
        Assert.False(_host.Pcs.Sharing.IsOn);
        center.Start();
        Assert.True(_host.Pcs.Sharing.IsOn);
    }

    [Fact]
    public void KeepingAloneDoesNotTurnTheSharingOn()
    {
        using var center = Open();
        center.SetKept(true);
        Assert.False(_host.Pcs.Sharing.IsOn);
        center.SetShared(true);
        center.SetShared(false);
        Assert.False(_host.Pcs.Sharing.IsOn);
        Assert.DoesNotContain("closed", _calls);
    }

    [Fact]
    public void ATextAndAPictureAreUsable()
    {
        Assert.True(new DecodedContent(ClipboardContent.OfText("text")!) is { IsUsable: true, Picture: null });
        Assert.True(new DecodedContent(ClipboardContent.OfPicture(Png())!) is { IsUsable: true, Picture.PixelWidth: 40, Picture.PixelHeight: 30 });
    }

    [Theory]
    [InlineData(24)]
    [InlineData(33)]
    [InlineData(60)]
    public void APictureThatIsCutOffIsNotUsable(int length) =>
        Assert.True(new DecodedContent(ClipboardContent.OfPicture(Png()[..length])!) is { IsUsable: false, Picture: null });

    private ClipboardCenter Open() => new(_host.Instance, _host.Pcs.Sharing, _ => new FakeClipboard(_calls, () => _host.Pcs.Sharing.IsOn));

    private static byte[] Png()
    {
        var points = new byte[40 * 3 * 30];
        new Random(1).NextBytes(points);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(40, 30, 96, 96, PixelFormats.Bgr24, null, points, 120)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private sealed class FakeClipboard(List<string> calls, Func<bool> isOn) : ISystemClipboard
    {
        public void Share(bool shares) => calls.Add($"share {shares}, on {isOn()}");

        public void Keep(bool keeps) => calls.Add($"keep {keeps}");

        public void Copy(ClipboardEntry entry, Action copied) => copied();

        public void Dispose() => calls.Add("closed");
    }
}
