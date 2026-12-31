using LazyControl.Core;

namespace LazyControl.Tests.Phones;

public sealed class PhoneReportTests
{
    private readonly RecordingPlayer _player = new();
    private readonly ReportPlayer _reports;

    public PhoneReportTests() => _reports = new(_player, () => 0);

    [Theory]
    [InlineData(0x04, "vk 41")]
    [InlineData(0x1D, "vk 5a")]
    [InlineData(0x1E, "vk 31")]
    [InlineData(0x26, "vk 39")]
    [InlineData(0x27, "vk 30")]
    [InlineData(0x28, "key 1c")]
    [InlineData(0x2A, "key e")]
    [InlineData(0x2B, "key f")]
    [InlineData(0x36, "key 33")]
    public void APhoneMeansLettersAndDigitsAndOtherwisePositions(byte usage, string key)
    {
        _reports.UsesVirtualKeys = true;
        _reports.Play(1, Hid.Keyboard(Modifiers.None, usage));
        _reports.Play(1, Hid.Keyboard(Modifiers.None));
        Assert.Equal([$"{key} down", $"{key} up"], _player.Calls);
    }

    [Theory]
    [InlineData(0x04, "key 1e")]
    [InlineData(0x1D, "key 2c")]
    [InlineData(0x27, "key b")]
    public void APcMeansPositions(byte usage, string key)
    {
        _reports.Play(1, Hid.Keyboard(Modifiers.None, usage));
        Assert.Equal([$"{key} down"], _player.Calls);
    }

    [Fact]
    public void TextIsTypedWithShiftEnterAndTab()
    {
        _reports.Type("a\n\tb\U0001F44D");
        Assert.Equal(["text a", "key 2a down", "key 1c down", "key 1c up", "key 2a up", "key f down", "key f up", "text b\U0001F44D"], _player.Calls);
    }

    [Fact]
    public void AReleaseThatWindowsDropsIsRepeatedWithTheSameKeyAlsoAfterAChangeOfTheController()
    {
        _reports.UsesVirtualKeys = true;
        _reports.Play(1, Hid.Keyboard(Modifiers.None, 0x04));
        _player.IsBlocked = true;
        _reports.Release();
        _reports.UsesVirtualKeys = false;
        _player.IsBlocked = false;
        _player.Forget();
        _reports.ReleaseMissed();
        Assert.Equal(["vk 41 up"], _player.Calls);
    }

    [Fact]
    public void ShiftOfALineFeedIsReleasedLaterWhenWindowsDropsIt()
    {
        _player.IsBlocked = true;
        _reports.Type("\n");
        _player.IsBlocked = false;
        _player.Forget();
        _reports.ReleaseMissed();
        Assert.Contains("key 2a up", _player.Calls);
        Assert.Empty(_player.Held());
    }

    [Fact]
    public void AHeldKeyIsRepeatedByItsVirtualKey()
    {
        var now = 0L;
        _player.RepeatDelayMs = 500;
        var reports = new ReportPlayer(_player, () => now) { UsesVirtualKeys = true };
        reports.Play(1, Hid.Keyboard(Modifiers.None, 0x05));
        now = 500;
        reports.Repeat();
        Assert.Equal(["vk 42 down", "vk 42 down"], _player.Calls);
    }
}
