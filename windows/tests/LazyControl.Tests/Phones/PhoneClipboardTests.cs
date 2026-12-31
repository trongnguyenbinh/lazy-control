using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class PhoneClipboardTests : IDisposable
{
    private const string Phone = "pc:phone";
    private const string Desk = "pc:desk";
    private const string On = "\u0001";
    private const string Off = "\0";
    private readonly TestFolder _folder = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FakePort _port = new();
    private readonly ClipboardSharing _sharing;
    private readonly ConcurrentQueue<StatusMessage> _notices = [];
    private readonly List<(string?, string)> _arrived = [];

    public PhoneClipboardTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone, SendsClipboard = true, ReceivesClipboard = true });
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, SendsClipboard = true, ReceivesClipboard = true });
        _sharing = new(_port, _profiles);
        _sharing.Notice += _notices.Enqueue;
        _sharing.Arrived += (content, address) => _arrived.Add((content.Text, address));
        _sharing.SetOn(true);
    }

    public void Dispose()
    {
        _sharing.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task APhoneHearsWhetherThisPcTakesItsClipboard()
    {
        _port.Connect(Phone, 4);
        Assert.Equal((Phone, PcMessageType.ClipboardOn, On), await _port.NextAsync());
        _profiles.Update(Phone, saved => saved!.WithSendsClipboard(false));
        Assert.Equal((Phone, PcMessageType.ClipboardOn, Off), await _port.NextAsync());
        _sharing.SetOn(false);
        await _port.StaysSilentAsync();
        _profiles.Update(Phone, saved => saved!.WithSendsClipboard(true));
        await _port.StaysSilentAsync();
        _sharing.SetOn(true);
        Assert.Equal(On, await _port.NextJsonAsync());
        _profiles.Update(Phone, saved => saved!.WithReceivesClipboard(false));
        await _port.StaysSilentAsync();
        _sharing.SetOn(false);
        Assert.Equal(Off, await _port.NextJsonAsync());
    }

    [Fact]
    public async Task EachSessionStartsWithTheAnswerAlsoWhenItIsNo()
    {
        _sharing.SetOn(false);
        _port.Connect(Phone, 4);
        Assert.Equal((Phone, PcMessageType.ClipboardOn, Off), await _port.NextAsync());
        _port.Disconnect(Phone);
        _port.Connect(Phone, 4);
        Assert.Equal((Phone, PcMessageType.ClipboardOn, Off), await _port.NextAsync());
        _port.Connect(Phone, 4);
        Assert.Equal((Phone, PcMessageType.ClipboardOn, Off), await _port.NextAsync());
    }

    [Theory]
    [InlineData(Desk, 4)]
    [InlineData(Phone, 3)]
    public async Task APcAndAnOlderAppHearNothing(string address, int version)
    {
        _port.Connect(address, version);
        _sharing.SetOn(false);
        _sharing.SetOn(true);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task APhoneGetsWhatIsCopiedOnlyWhileItTakesIt()
    {
        await ConnectAsync(takes: false);
        await AssertNotSentAsync("early");
        _port.Receive(Phone, PcMessageType.ClipboardOn, On);
        Assert.True(_sharing.HasReceiver);
        Copy("one");
        Assert.Equal((Phone, PcMessageType.Text, "one"), await _port.NextAsync());
        _port.Receive(Phone, PcMessageType.ClipboardOn, Off);
        await AssertNotSentAsync("two");
        _port.Receive(Phone, PcMessageType.ClipboardOn, On);
        await _port.StaysSilentAsync();
        await ConnectAsync(takes: false);
        await AssertNotSentAsync("three");
    }

    [Fact]
    public async Task APhoneGetsNothingWithoutThePermissionOrTheSwitch()
    {
        await ConnectAsync(takes: true);
        _profiles.Update(Phone, saved => saved!.WithReceivesClipboard(false));
        await AssertNotSentAsync("one");
        _profiles.Update(Phone, saved => saved!.WithReceivesClipboard(true));
        _sharing.SetOn(false);
        await _port.NextAsync();
        await AssertNotSentAsync("two");
    }

    [Theory]
    [InlineData("phone")]
    [InlineData("permission")]
    [InlineData("switch")]
    [InlineData("session")]
    public async Task ContentThatWaitsIsDroppedWhenItIsNoLongerWanted(string change)
    {
        await ConnectAsync(takes: true);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isSending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = type =>
        {
            if (type != PcMessageType.Text) return Task.CompletedTask;
            isSending.TrySetResult();
            return release.Task;
        };
        Copy("one");
        await isSending.Task.WaitAsync(Limits.Wait);
        Copy("two");
        switch (change)
        {
            case "phone":
                _port.Receive(Phone, PcMessageType.ClipboardOn, Off);
                break;
            case "permission":
                _profiles.Update(Phone, saved => saved!.WithReceivesClipboard(false));
                _profiles.Update(Phone, saved => saved!.WithReceivesClipboard(true));
                break;
            case "switch":
                _sharing.SetOn(false);
                _sharing.SetOn(true);
                break;
            case "session":
                _port.Connect(Phone, 4);
                break;
        }
        _port.Receive(Phone, PcMessageType.ClipboardOn, On);
        release.SetResult();
        await Task.Delay(200);
        Copy("three");
        var sent = new List<string>();
        while (!sent.Contains("three"))
            if (await _port.NextAsync() is { Type: PcMessageType.Text } next) sent.Add(next.Json);
        Assert.Equal(["one", "three"], sent);
    }

    [Fact]
    public async Task APcGetsWhatIsCopiedWithoutTellingThatItTakesIt()
    {
        _port.Connect(Desk, 4);
        Copy("one");
        Assert.Equal((Desk, PcMessageType.Text, "one"), await _port.NextAsync());
    }

    [Fact]
    public async Task ContentThatIsTooLargeIsReportedOnlyWhenThePhoneWouldGetIt()
    {
        await ConnectAsync(takes: false);
        Copy(new string('a', 1_048_577));
        Assert.Empty(_notices);
        _port.Receive(Phone, PcMessageType.ClipboardOn, On);
        Copy(new string('a', 1_048_577));
        Assert.Equal([new StatusMessage(MessageId.ClipboardTooLarge)], _notices);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task ContentOfAPhoneIsTakenOnlyWithPermissionAndSwitch()
    {
        await ConnectAsync(takes: false);
        _port.Receive(Phone, PcMessageType.Text, "one");
        _profiles.Update(Phone, saved => saved!.WithSendsClipboard(false));
        _port.Receive(Phone, PcMessageType.Text, "two");
        _port.Receive(Phone, PcMessageType.Text, "");
        _profiles.Update(Phone, saved => saved!.WithSendsClipboard(true));
        _sharing.SetOn(false);
        _port.Receive(Phone, PcMessageType.Text, "three");
        _port.Receive(Phone, PcMessageType.Picture, "no picture");
        _sharing.SetOn(true);
        Assert.Throws<InvalidDataException>(() => _port.Receive(Phone, PcMessageType.Text, ""));
        Assert.Throws<InvalidDataException>(() => _port.Receive(Phone, PcMessageType.Picture, "no picture"));
        Assert.Equal([("one", Phone)], _arrived);
    }

    [Fact]
    public async Task CopiedFilesAreNeverOfferedToAPhone()
    {
        _profiles.Update(Phone, saved => saved!.WithReceivesFiles(true).WithSendsFiles(true));
        using var files = new FileSharing(_port, _profiles, () => _folder.Path);
        files.SetOn(true);
        _port.Connect(Phone, 4);
        var greetings = new[] { (await _port.NextAsync()).Type, (await _port.NextAsync()).Type };
        Assert.Equal([PcMessageType.FilesOn, PcMessageType.ClipboardOn], greetings.Order());
        _port.Receive(Phone, PcMessageType.ClipboardOn, On);
        _port.Receive(Phone, PcMessageType.FilesOn, On);
        Assert.Single(files.Receivers);
        files.Copied([Path.Combine(_folder.Path, "devices.json")]);
        Assert.False(files.HasCopied);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task ACopyOfferEndsWhenThePcTurnsOutToBeAPhone()
    {
        _profiles.Update(Desk, saved => saved!.WithReceivesFiles(true));
        using var files = new FileSharing(_port, _profiles, () => _folder.Path);
        files.SetOn(true);
        _port.Connect(Desk, 4);
        _port.Receive(Desk, PcMessageType.FilesOn, On);
        files.Copied([Path.Combine(_folder.Path, "devices.json")]);
        Assert.True(files.HasCopied);
        _profiles.Update(Desk, saved => saved! with { Kind = DeviceKind.Phone });
        await Limits.Until(() => !files.HasCopied);
    }

    private void Copy(string text) => _sharing.Copied(ClipboardContent.OfText(text)!);

    private async Task AssertNotSentAsync(string text)
    {
        Assert.False(_sharing.HasReceiver);
        Copy(text);
        await _port.StaysSilentAsync();
    }

    private async Task ConnectAsync(bool takes)
    {
        _port.Connect(Phone, 4);
        Assert.Equal(PcMessageType.ClipboardOn, (await _port.NextAsync()).Type);
        if (takes) _port.Receive(Phone, PcMessageType.ClipboardOn, On);
    }
}
