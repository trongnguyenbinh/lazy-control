using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using LazyControl.Tests.Phones;
using LazyControl.Trial.Lan;

namespace LazyControl.Trial.Tests;

public sealed class LanTrialTests : IClassFixture<TestKeys>, IDisposable
{
    private readonly TestFolder _folder = new();
    private readonly TestKeys _keys;
    private readonly PcIdentity _identity;
    private readonly TrialPc _pc;
    private readonly PhonePeer _peer;
    private readonly SimulatedPhone _phone;
    private readonly SimulatedPage _page;
    private readonly LanTrial _trial;
    private readonly ConcurrentQueue<string> _printed = [];
    private readonly ConcurrentQueue<string> _adb = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly TrialPace _pace = new()
    {
        Clicks = 20, ClickPause = TimeSpan.Zero, EchoPause = TimeSpan.Zero, DragTime = TimeSpan.FromMilliseconds(500),
        DragStep = TimeSpan.FromMilliseconds(10), DragRest = TimeSpan.FromMilliseconds(5), AnswerLimit = TimeSpan.FromSeconds(2),
        BusyLimit = TimeSpan.FromMilliseconds(100), StopLimit = TimeSpan.FromSeconds(10)
    };
    private Action<string> _onPrint = _ => { };

    public LanTrialTests(TestKeys keys)
    {
        _keys = keys;
        _identity = _keys.Open(Path.Combine(_folder.Path, "phone.cer"));
        var trial = Path.Combine(_folder.Path, "trial");
        new DeviceProfileStore(Path.Combine(trial, "devices.json")).Save(
            new(DeviceProfile.PcAddress(_identity.Id), "Tab") { Approved = true, Kind = DeviceKind.Phone });
        _pc = new(trial, _keys.Add());
        _peer = new(_identity, _pc.ListeningPort);
        _page = new(_peer);
        _phone = new(_peer);
        _trial = new(_pc, new(RunAdb), _pace, line =>
        {
            _printed.Enqueue(line);
            _onPrint(line);
        });
    }

    public void Dispose()
    {
        _phone.Dispose();
        _page.Dispose();
        _pc.Dispose();
        _identity.Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Fact]
    public async Task ClicksAreMeasuredAndControlEndsWithLeave()
    {
        await ConnectAsync();
        await _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(20, _page.Presses);
        await Limits.Until(() => _phone.Log[^1] == "leave");
        Assert.Equal(["enter {\"edge\":1,\"fraction\":0.5}", "move 0 250 0 0", "press 1", "lift"], _phone.Log.Take(4));
        Assert.Equal(43, _phone.Log.Count);
        Assert.Contains(_printed, line => line.StartsWith("Cable, there and back: half ") && line.EndsWith("lost 0 of 20"));
        Assert.Contains(_printed, line => line.StartsWith("Clicks, without the ") && line.EndsWith("lost 0 of 20"));
        Assert.Contains(_printed, line => line.StartsWith("Limit: half under 60 ms and 95 % under 120 ms: "));
        Assert.Contains("These times run from the report of the PC to the touch on the device, one way. The design calls its limit a round trip.", _printed);
        Assert.Equal(["shell ip -f inet addr show wlan0", "forward tcp:0 localabstract:lazycontrol.touchtest",
            "shell am start --activity-single-top -n io.github.hlgaukll.lazycontrol/.touchtest.TouchTestActivity",
            $"forward --remove tcp:{_page.Port}"], _adb);
    }

    [Fact]
    public async Task ClicksWithoutAnAnswerOrCancelledAreLost()
    {
        _page.SignalOfPress = number => number switch { 3 => 0, 7 => 4, _ => 1 };
        await ConnectAsync();
        await _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Contains(_printed, line => line.StartsWith("Clicks, with the cable: ") && line.EndsWith("95 % lost, lost 2 of 20"));
        Assert.Contains("Limit: half under 60 ms and 95 % under 120 ms: does not pass.", _printed);
    }

    [Fact]
    public async Task ADragKeepsTheButtonHeldAndStaysNearTheMiddle()
    {
        await ConnectAsync();
        await _trial.DragAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(1, _page.Presses);
        Assert.True(_page.Positions.Count > 1);
        var position = 0;
        Assert.All(_page.Positions, step => Assert.InRange(position += step, -100, 100));
        Assert.Contains("The finger stayed down.", _printed);
        Assert.Contains(_printed, line => line.StartsWith("Limit: 95 % under 150 ms and the finger stays down: "));
        await Limits.Until(() => _phone.Log[^1] == "leave");
        Assert.Equal("lift", _phone.Log[^2]);
    }

    [Fact]
    public async Task ADragThatIsCancelledEndsAndSaysSo()
    {
        _page.LiftsAtMove = 4;
        await ConnectAsync();
        await _trial.DragAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(5, _page.Positions.Count);
        Assert.Contains(_printed, line => line.StartsWith("The finger was lifted or cancelled after "));
        Assert.Single(_printed, line => line.Contains("pass"));
        Assert.Contains("Limit: 95 % under 150 ms and the finger stays down: does not pass.", _printed);
        await Limits.Until(() => _phone.Log[^1] == "cancel");
    }

    [Fact]
    public async Task StopIsTriedTenTimesWithClicksAndTenTimesWithScrolling()
    {
        _onPrint = line =>
        {
            if (line.EndsWith("touch Stop on the sign now.")) _ = StopAfterInputAsync();
            else if (line.Contains("ended control after")) _ = _phone.TellAsync("ready");
        };
        await ConnectAsync();
        await _trial.StopAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(30));
        var ends = _printed.Where(line => line.Contains("ended control after")).ToList();
        Assert.Equal(20, ends.Count);
        Assert.All(ends, line => Assert.EndsWith(" s.", line));
        Assert.StartsWith("Clicks 1 of 10", ends[0]);
        Assert.StartsWith("Scrolling 10 of 10", ends[19]);
        Assert.True(_page.Presses >= 100);
        Assert.True(_page.Scrolls >= 100);
        Assert.Equal(20, _phone.Log.Count(entry => entry.StartsWith("enter")));
    }

    [Fact]
    public async Task AnEndThatStillAllowsControlIsNotCalledStop()
    {
        _onPrint = line =>
        {
            if (line.StartsWith("Clicks 1 of 10: touch")) _ = _phone.SendAsync(PcMessageType.TakeBack);
            if (line.EndsWith("This was not Stop. Failed.")) _stop.Cancel();
        };
        await ConnectAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _trial.StopAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Contains(_printed, line => line.EndsWith("but it still allows control. This was not Stop. Failed."));
    }

    [Fact]
    public async Task CtrlCLeavesWithoutLiftingAHeldButton()
    {
        _page.SignalOfPress = number =>
        {
            if (number == 4) _stop.Cancel();
            return 0;
        };
        await ConnectAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        await Limits.Until(() => _phone.Log[^1] == "cancel");
        Assert.Equal(["press 1", "leave", "cancel"], _phone.Log.TakeLast(3));
        Assert.Equal($"forward --remove tcp:{_page.Port}", _adb.Last());
    }

    [Fact]
    public async Task ALostConnectionEndsTheMeasurement()
    {
        _page.SignalOfPress = number =>
        {
            if (number == 4) _peer.Dispose();
            return 1;
        };
        await ConnectAsync();
        var error = await Assert.ThrowsAsync<TrialException>(() => _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal("The connection to the device was lost.", error.Message);
    }

    [Fact]
    public async Task ARefusalAndAClosedPageSendNoInput()
    {
        _phone.HasOtherPc = true;
        await ConnectAsync();
        var refused = await Assert.ThrowsAsync<TrialException>(() => _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal("The device refused control or did not answer. Another PC may control it.", refused.Message);
        await Limits.Until(() => _phone.Log[^1] == "leave");
        _page.IsOpen = false;
        _phone.HasOtherPc = false;
        var closed = await Assert.ThrowsAsync<TrialException>(() => _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.StartsWith("The page of the delay test does not answer.", closed.Message);
        Assert.Equal(["enter {\"edge\":1,\"fraction\":0.5}", "leave"], _phone.Log);
    }

    [Fact]
    public async Task ARoundInWhichControlDoesNotEndFailsAndTheNextOneStarts()
    {
        var trial = new LanTrial(_pc, new(RunAdb), _pace with { StopLimit = TimeSpan.FromMilliseconds(300) }, line =>
        {
            _printed.Enqueue(line);
            if (line.StartsWith("Clicks 2 of 10: control did not end")) _stop.Cancel();
        });
        await ConnectAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => trial.StopAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Contains("Clicks 1 of 10: control did not end within 0.3 s. Failed.", _printed);
        Assert.Contains("Clicks 2 of 10: control did not end within 0.3 s. Failed.", _printed);
        await Limits.Until(() => _phone.Log.Count(entry => entry == "leave") == 2);
        Assert.DoesNotContain(_printed, line => line.Contains("ended control after"));
    }

    [Fact]
    public async Task ControlTakenBackWhileEnteringIsNotCalledARefusal()
    {
        _phone.Answers = false;
        _peer.Received += (address, message) =>
        {
            if (message.Type == PcMessageType.Enter) _ = _phone.SendAsync(PcMessageType.TakeBack);
        };
        await ConnectAsync();
        var error = await Assert.ThrowsAsync<TrialException>(() => _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal("The device took control back while the pointer entered.", error.Message);
        await Limits.Until(() => _phone.Log[^1] == "leave");
        Assert.Equal(0, _page.Presses);
    }

    [Fact]
    public async Task TenLostClicksInARowEndTheMeasurement()
    {
        _page.SignalOfPress = number => number < 3 ? (byte)1 : (byte)4;
        await ConnectAsync();
        var error = await Assert.ThrowsAsync<TrialException>(() => _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal("Stopped: 10 in a row were lost, after 13 of 20.", error.Message);
        Assert.Equal(13, _page.Presses);
        await Limits.Until(() => _phone.Log[^1] == "leave");
    }

    [Fact]
    public async Task ADeviceThatDoesNotAnswerIsGivenUp()
    {
        var trial = new LanTrial(_pc, new(RunAdb), _pace with { LinkLimit = TimeSpan.FromMilliseconds(300) }, _printed.Enqueue);
        var error = await Assert.ThrowsAsync<TrialException>(() => trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal("The device did not answer within 0.3 s. Check that Lazy Control is open on it, that it is on the same Wi-Fi as this PC, "
            + "and that nothing else on it uses port 48610.", error.Message);
        Assert.Equal($"forward --remove tcp:{_page.Port}", _adb.Last());
    }

    [Theory]
    [InlineData("error: more than one device/emulator", true)]
    [InlineData("error: no devices/emulators found", false)]
    public void TwoDevicesOnAdbNameTheVariableThatChoosesOne(string shown, bool isNamed)
    {
        var text = Adb.Explain(["shell", "ip"], shown);
        Assert.StartsWith($"adb shell ip failed. {shown}", text);
        Assert.Equal(isNamed, text.Contains("ANDROID_SERIAL"));
    }

    [Fact]
    public async Task WaitsUntilTheDeviceAllowsControl()
    {
        await _phone.ConnectAsync();
        await _phone.TellAsync("off");
        _onPrint = line =>
        {
            if (line.StartsWith("Waiting for control.")) _ = _phone.TellAsync("locked");
            else if (line == "Unlock the device.") _ = _phone.TellAsync("ready");
        };
        await _trial.ClickAsync(_stop.Token).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Contains("Unlock the device.", _printed);
        Assert.Equal(20, _page.Presses);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PairsAnewAndForgetsTheEarlierDevice(bool isConfirmed)
    {
        using var identity = _keys.Open(Path.Combine(_folder.Path, "other.cer"));
        using var other = new PcNetwork(identity, "Other", _folder.Profiles("other.json"), new() { Bind = IPAddress.Loopback, Port = 0, Discover = false });
        var digits = new ConcurrentQueue<string>();
        ConfirmPairing Answer(bool answer) => (_, shown, _) =>
        {
            digits.Enqueue(shown);
            return Task.FromResult(answer);
        };
        other.PairingOpen = true;
        other.Confirm = Answer(true);
        other.Start();
        var pairing = _pc.PairAsync("127.0.0.1", other.Port, Answer(isConfirmed), _stop.Token).WaitAsync(TimeSpan.FromSeconds(20));
        if (isConfirmed)
        {
            await pairing;
            Assert.Equal(2, digits.Count);
            Assert.Single(digits.Distinct());
            Assert.Equal(DeviceProfile.PcAddress(identity.Id), _pc.Phone);
            return;
        }
        Assert.Contains("(Cancelled)", (await Assert.ThrowsAsync<TrialException>(() => pairing)).Message);
        Assert.Null(_pc.Phone);
    }

    [Fact]
    public void ForgetDeletesTheKeyAndTheFolder()
    {
        var folder = Path.Combine(_folder.Path, "gone");
        var key = _keys.Add();
        new TrialPc(folder, key).Dispose();
        Assert.True(CngKey.Exists(key));
        TrialPc.Forget(folder, key);
        Assert.False(CngKey.Exists(key));
        Assert.False(Directory.Exists(folder));
        TrialPc.Forget(folder, key);
    }

    [Theory]
    [InlineData("30: wlan0: <UP>\n    inet 192.168.3.20/24 brd 192.168.3.255 scope global wlan0", "192.168.3.20")]
    [InlineData("", null)]
    public async Task ReadsTheAddressOfTheDevice(string shown, string? address)
    {
        var adb = new Adb((_, _) => Task.FromResult(shown));
        if (address is null) await Assert.ThrowsAsync<TrialException>(() => adb.AddressAsync(_stop.Token));
        else Assert.Equal(address, await adb.AddressAsync(_stop.Token));
    }

    private async Task ConnectAsync()
    {
        await _phone.ConnectAsync();
        await _phone.TellAsync("ready");
    }

    private async Task StopAfterInputAsync()
    {
        var before = _page.Presses + _page.Scrolls;
        await Limits.Until(() => _page.Presses + _page.Scrolls >= before + 10);
        await _phone.StopAsync("off");
    }

    private Task<string> RunAdb(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        _adb.Enqueue(string.Join(' ', arguments));
        return Task.FromResult(arguments[0] == "forward" ? $"{_page.Port}\n" : "inet 192.0.2.1/24");
    }
}
