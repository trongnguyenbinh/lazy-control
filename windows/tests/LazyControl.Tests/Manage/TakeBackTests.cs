using System.Diagnostics;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class TakeBackTests : IDisposable
{
    private const string Desk = "pc:desk";
    private readonly TestFolder _folder = new();
    private readonly FakePort _port = new();
    private readonly RemoteControl _remote;

    public TakeBackTests()
    {
        var profiles = _folder.Profiles();
        profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true, ControlsThisPc = true });
        _remote = new(_port, profiles, () => new([]), new StillPlayer(), _ => true);
        _port.Connect(Desk, 3);
    }

    public void Dispose()
    {
        _remote.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task WaitsUntilTheMessageIsHandedToTheNetwork()
    {
        await EnterAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = _ => held.Task;
        var taken = Task.Run(() =>
        {
            var watch = Stopwatch.StartNew();
            _remote.TakeBackAndWait();
            return held.Task.IsCompleted || watch.Elapsed.TotalSeconds >= 0.9;
        });
        await Limits.Until(() => _remote.Controller is null);
        await Task.Delay(50);
        held.SetResult();
        Assert.True(await taken.WaitAsync(Limits.Wait), "The call returned before the message was handed over.");
        Assert.Equal(PcMessageType.TakeBack, (await _port.NextAsync()).Type);
    }

    [Fact]
    public async Task WaitsAtMostOneSecond()
    {
        await EnterAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.BeforeSend = _ => held.Task;
        try
        {
            var waited = await Task.Factory.StartNew(() =>
            {
                var watch = Stopwatch.StartNew();
                _remote.TakeBackAndWait();
                return watch.Elapsed.TotalSeconds;
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).WaitAsync(Limits.Wait);
            Assert.InRange(waited, 0.9, 2);
            Assert.Null(_remote.Controller);
        }
        finally
        {
            held.SetResult();
        }
    }

    [Fact]
    public async Task ALostConnectionOrNoControlCausesNoError()
    {
        _remote.TakeBackAndWait();
        await EnterAsync();
        _port.BeforeSend = _ => throw new IOException("lost");
        _remote.TakeBackAndWait();
        Assert.Null(_remote.Controller);
    }

    private async Task EnterAsync()
    {
        _port.Receive(Desk, PcMessageType.Enter, """{"edge":null,"fraction":0}""");
        while ((await _port.NextAsync()).Type != PcMessageType.EnterReply) { }
        Assert.Equal(Desk, _remote.Controller);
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
        public void Media(int virtualKey, bool down) { }
        public void VirtualKey(int virtualKey, bool down) { }
        public void Text(string text) { }
    }
}
