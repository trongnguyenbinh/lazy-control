using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class PhoneRemoteTests : IDisposable
{
    private static readonly DeviceProfile Phone = new("pc:phone", "Tab") { Kind = DeviceKind.Phone, Approved = true, ControlsThisPc = true };
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly string _folder = Directory.CreateTempSubdirectory("lazy-control-tests-").FullName;
    private readonly List<JsonElement> _posts = [];
    private readonly AppHost _host;
    private readonly UiBridge _bridge;
    private string _phoneId = "";

    public PhoneRemoteTests()
    {
        _host = new(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]), new StillPlayer());
        _bridge = new(_host, json => _posts.Add(JsonDocument.Parse(json).RootElement), _ => { }, _ => { });
    }

    public void Dispose()
    {
        _bridge.Dispose();
        _host.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{_name}", throwOnMissingSubKey: false);
        if (Directory.Exists(_host.Instance.DataFolder)) Directory.Delete(_host.Instance.DataFolder, recursive: true);
        Directory.Delete(_folder, recursive: true);
        if (System.Security.Cryptography.CngKey.Exists(_host.Instance.KeyName)) System.Security.Cryptography.CngKey.Open(_host.Instance.KeyName).Delete();
    }

    [Fact]
    public void ThePageStopsAPhoneAndAllowsItAgain()
    {
        _host.Profiles.Save(Phone);
        Assert.True(Device() is var allowed && allowed.GetProperty("mayBeStopped").GetBoolean() && !allowed.GetProperty("controlStopped").GetBoolean());
        Receive("""{"action":"stopControl","address":"pc:phone"}""");
        Assert.True(SpinWait.SpinUntil(() => Device().GetProperty("controlStopped").GetBoolean(), 3000));
        Assert.True(Device() is var stopped && !stopped.GetProperty("mayBeStopped").GetBoolean() && stopped.GetProperty("controlsThisPc").GetBoolean());
        Receive("""{"action":"allowControl","address":"pc:phone"}""");
        Assert.True(SpinWait.SpinUntil(() => Device().GetProperty("mayBeStopped").GetBoolean(), 3000));
    }

    [Fact]
    public void WithoutThePermissionNothingIsOffered()
    {
        _host.Profiles.Save(Phone.WithControlsThisPc(false));
        Assert.False(Device().GetProperty("mayBeStopped").GetBoolean());
        Assert.False(Device().GetProperty("controlStopped").GetBoolean());
        Assert.False(Device().GetProperty("isControlling").GetBoolean());
    }

    [Theory]
    [InlineData("en", "Back to this PC", "Return mouse and keyboard to this PC", "Stop Tab")]
    [InlineData("vi", "Về PC này", "Đưa chuột phím về PC", "Dừng Tab")]
    public void TheButtonInTheHeaderNamesThePhoneAndShowsTheKeyOnlyDuringControl(string language, string back, string label, string stop)
    {
        var texts = Texts.For(language);
        Assert.Equal(new UiReturn(null, back, label, true), UiReturn.From(texts, null, false));
        Assert.Equal(new UiReturn("pc:phone", stop, stop, true), UiReturn.From(texts, Phone, true));
        Assert.Equal(new UiReturn("pc:phone", stop, stop, false), UiReturn.From(texts, Phone, false));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("vi")]
    public void TheTooltipNamesThePhoneAndFits(string language)
    {
        var texts = Texts.For(language);
        Assert.Equal("Lazy Control", TrayLook.Tooltip(texts, null));
        Assert.Equal(texts.Format("pill.controlled", "Tab"), TrayLook.Tooltip(texts, "Tab"));
        for (var length = 90; length < 140; length++)
        {
            var tooltip = TrayLook.Tooltip(texts, "a" + string.Concat(Enumerable.Repeat("\U0001F44D", length / 2)));
            Assert.InRange(tooltip.Length, 1, 127);
            Assert.Equal(tooltip, tooltip.Normalize());
            Assert.EndsWith(texts["pill.controlled"][3..], tooltip);
        }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(32)]
    public void TheIconDuringControlHasAnotherOutline(int size)
    {
        using var controlled = TrayLook.Draw(new(size, size));
        using var icon = TrayLook.DrawControlled(new(size, size));
        Assert.Equal(size, icon.Width);
        Assert.Equal(0, controlled.GetPixel(0, 0).A);
        Assert.Equal(255, controlled.GetPixel(size / 2, size / 2).A);
    }

    [Fact]
    public async Task APhoneThatControlsIsNamedEverywhereAndIsStoppedByTheHeader()
    {
        var names = new List<string>();
        var player = new StillPlayer();
        using var host = new AppHost(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]), player);
        host.PhoneStarted += names.Add;
        await RunAsync(async () =>
        {
            using var phone = await ConnectAsync(host);
            Assert.True(host.IsBusy);
            Assert.False(host.IsMouseTaken);
            Assert.Equal("Tab", host.ControllingPhone);
            var state = UiState.From(host);
            Assert.Equal(host.Texts.Format("pill.controlled", "Tab"), state.Status);
            Assert.Equal(host.Texts.Format("pill.controlled", "Tab"), state.Devices.Single().State);
            Assert.True(state is { IsBusy: true, Return: { HasKey: true, StopAddress: not null } } && state.Devices.Single().IsControlling);
            await Until(() => names.Count == 1);
            Assert.Equal([host.Texts.Format("pill.controlled", "Tab")], names);

            host.ReturnLocal();
            await Until(() => host.ControllingPhone is null && host.PhoneToStop is null);
            Assert.True(UiState.From(host).Devices.Single().ControlStopped);
            Assert.False(host.IsBusy);
        });
    }

    [Fact]
    public async Task TheSwitchForPhotosBeginsAndEndsALook()
    {
        using var host = new AppHost(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]), new StillPlayer());
        await RunAsync(async () =>
        {
            using var phone = await OpenSessionAsync(host);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var looks = new System.Collections.Concurrent.ConcurrentQueue<int>();
            _ = CollectLooksAsync(phone, looks);
            await phone.SendAsync(PcMessageType.ContentState, """{"photos":"ready"}"""u8.ToArray(), limit.Token);
            host.Pcs.Looks.SetVisible(DeviceProfile.PcAddress(_phoneId));
            await Task.Delay(100);
            Assert.Empty(looks);
            host.Pcs.SetShowsPhotos(true);
            await Until(() => looks.Count == 1);
            host.Pcs.SetShowsPhotos(false);
            await Until(() => looks.Count == 2);
            Assert.Equal([1, 0], looks);
        });
    }

    [Fact]
    public async Task OnlyTheDigitsThatAreShownConfirmAPairing() => await RunAsync(async () =>
    {
        var result = await PairFromOtherAsync(async () =>
        {
            await Until(() => _host.Pcs.Question is not null);
            var digits = _host.Pcs.Question!.Digits;
            _bridge.Receive("""{"action":"pairSame"}""", []);
            _bridge.Receive($$"""{"action":"pairSame","digits":"{{digits}}0"}""", []);
            await Task.Delay(100);
            Assert.False(_host.Pcs.Question!.Answered);
            _bridge.Receive($$"""{"action":"pairSame","digits":"{{digits}}"}""", []);
        });
        Assert.Equal(PairingResult.Paired, result);
    });

    [Fact]
    public async Task WhileAPhoneControlsNothingIsPairedOrTurnedOnButTurningOffWorks() => await RunAsync(async () =>
    {
        using var phone = await ConnectAsync(_host);
        var address = DeviceProfile.PcAddress(_phoneId);
        var refusal = _host.Texts.Describe(new(MessageId.NotWhileControlled));
        _bridge.Receive($$"""{"action":"sendsFiles","address":"{{address}}","enabled":true}""", []);
        await Until(() => UiState.From(_host).Status == refusal);
        Assert.False(_host.Profiles.For(address)!.SendsFiles);

        Assert.NotEqual(PairingResult.Paired, await PairFromOtherAsync(() => Task.CompletedTask));
        Assert.Null(_host.Pcs.Question);
        Assert.Single(_host.Profiles.All());

        _bridge.Receive($$"""{"action":"controlsThisPc","address":"{{address}}","enabled":false}""", []);
        await Until(() => _host.ControllingPhone is null);
        Assert.False(_host.Profiles.For(address)!.ControlsThisPc);
        Assert.True(_host.Pcs.Remote.IsGuarded);
    });

    private async Task<PairingResult> PairFromOtherAsync(Func<Task> whenAsked)
    {
        _host.Pcs.SetPairingOpen(true);
        _host.Pcs.SetOn(true);
        await Until(() => _host.Pcs.OwnAddress is not null);
        var key = $"LazyControl.Tests.{_name}.Other";
        using var identity = PcIdentity.Open(Path.Combine(_folder, "other.cer"), key);
        try
        {
            using var other = new PcNetwork(identity, "Other", new(Path.Combine(_folder, "other.json")), new() { Bind = IPAddress.Loopback, Port = 0, Discover = false })
            {
                Confirm = (_, _, _) => Task.FromResult(true)
            };
            other.Start();
            var pairing = other.PairAsync("127.0.0.1", int.Parse(_host.Pcs.OwnAddress!.Split(':')[1]), null, default);
            await whenAsked();
            return await pairing.WaitAsync(TimeSpan.FromSeconds(20));
        }
        finally
        {
            System.Security.Cryptography.CngKey.Open(key).Delete();
        }
    }

    private static async Task CollectLooksAsync(PcChannel phone, System.Collections.Concurrent.ConcurrentQueue<int> looks)
    {
        try
        {
            while (true)
                if (await phone.ReceiveAsync(default) is { Type: PcMessageType.ContentOn } message) looks.Enqueue(message.AsContentOn);
        }
        catch (Exception)
        {
            return;
        }
    }

    private async Task<PcChannel> ConnectAsync(AppHost host)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var control = await OpenSessionAsync(host);
        await control.SendAsync(PcMessageType.Enter, """{"fraction":0}"""u8.ToArray(), limit.Token);
        _ = AnswerAsync(control);
        await Until(() => host.ControllingPhone is not null);
        return control;
    }

    private async Task<PcChannel> OpenSessionAsync(AppHost host)
    {
        host.Pcs.SetOn(true);
        await Until(() => host.Pcs.OwnAddress is not null);
        var port = int.Parse(host.Pcs.OwnAddress!.Split(':')[1]);
        Assert.NotEqual(48610, port);
        using var identity = PcIdentity.Open(Path.Combine(_folder, "phone.cer"), $"LazyControl.Tests.{_name}");
        try
        {
            _phoneId = identity.Id;
            host.Profiles.Save(Phone with { Address = DeviceProfile.PcAddress(_phoneId) });
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var control = await PcChannel.ConnectAsync("127.0.0.1", port, identity, limit.Token);
            await control.SendAsync(PcMessageType.Hello, Encoding.UTF8.GetBytes(
                """{"version":4,"name":"Tab","purpose":"session","session":"0123456789abcdef0123456789abcdef","kind":"phone"}"""), limit.Token);
            await control.ReceiveHelloAsync(limit.Token);
            return control;
        }
        finally
        {
            System.Security.Cryptography.CngKey.Open($"LazyControl.Tests.{_name}").Delete();
        }
    }

    private static async Task AnswerAsync(PcChannel control)
    {
        try
        {
            while (true)
            {
                await control.SendAsync(PcMessageType.Alive, default, default);
                await Task.Delay(200);
            }
        }
        catch (Exception)
        {
            return;
        }
    }

    private static async Task Until(Func<bool> isTrue)
    {
        var end = Environment.TickCount64 + 10_000;
        while (!isTrue())
        {
            Assert.True(Environment.TickCount64 < end, "The condition did not become true in time.");
            await Task.Delay(10);
        }
    }

    private static Task RunAsync(Func<Task> action)
    {
        var frame = new DispatcherFrame();
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var running = action();
        running.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        SynchronizationContext.SetSynchronizationContext(null);
        return running;
    }

    private JsonElement Device()
    {
        Receive("""{"action":"ready"}""");
        return _posts.Last(json => json.GetProperty("type").GetString() == "state").GetProperty("devices").EnumerateArray().Single();
    }

    private void Receive(string json)
    {
        _bridge.Receive(json, []);
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    private sealed class StillPlayer : IInputPlayer
    {
        public (int X, int Y) Cursor => (0, 0);
        public bool IsBlocked => false;
        public int RepeatDelayMs => 500;
        public int RepeatIntervalMs => 30;
        public void MoveTo(int x, int y) { }
        public void Button(MouseButtons button, bool down) { }
        public void Wheel(int notches, bool horizontal) { }
        public void Key(int keyId, bool down) { }
        public void VirtualKey(int virtualKey, bool down) { }
        public void Text(string text) { }
        public void Media(int virtualKey, bool down) { }
    }
}
