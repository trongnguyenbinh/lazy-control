using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Screens;

internal sealed class ScreenPort : IScreenPort
{
    private readonly ConcurrentQueue<PcMessage> _sent = [];
    private volatile IReadOnlyList<RemoteDevice> _devices = [];
    private int _holds;

    public IReadOnlyList<RemoteDevice> Devices => _devices;
    public OpenFileLink? OpenFiles { get; set; }
    public Task Slowness { get; set; } = Task.CompletedTask;
    public int Holds => Volatile.Read(ref _holds);

    public event Action? DevicesChanged;
    public event Action<string, int>? Connected;
    public event Action<string, PcMessage>? Received;
    public event Action<string, bool>? ScreenChanged;
    public event Action<string>? ScreenFailed;

    public Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default)
    {
        _sent.Enqueue(new(type, content.ToArray()));
        return type == PcMessageType.Frame ? Slowness : Task.CompletedTask;
    }

    public void SetControl(string address, bool active)
    {
    }

    public void SetFiles(string address, bool on)
    {
    }

    public IDisposable HoldScreen(string address)
    {
        Interlocked.Increment(ref _holds);
        return new Held(this);
    }

    public void Connect(string address, int version = 4)
    {
        _devices = [.. _devices.Where(device => device.Address != address), new(address, "Desk")];
        Connected?.Invoke(address, version);
        DevicesChanged?.Invoke();
    }

    public void Disconnect(string address)
    {
        _devices = [.. _devices.Where(device => device.Address != address)];
        DevicesChanged?.Invoke();
    }

    public void Receive(string address, PcMessageType type, byte[] content) => Received?.Invoke(address, new(type, content));

    public void Open(string address, bool isOpen) => ScreenChanged?.Invoke(address, isOpen);

    public void Fail(string address) => ScreenFailed?.Invoke(address);

    public async Task<PcMessage> NextAsync(PcMessageType type)
    {
        PcMessage message = default;
        await Limits.Until(() => _sent.TryDequeue(out message));
        Assert.Equal(type, message.Type);
        return message;
    }

    public async Task NothingAsync()
    {
        await Task.Delay(50);
        Assert.Empty(_sent.Select(message => message.Type));
    }

    private sealed class Held(ScreenPort port) : IDisposable
    {
        private int _isReleased;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isReleased, 1) == 0) Interlocked.Decrement(ref port._holds);
        }
    }
}

internal sealed class FakeCapture : IScreenCapture
{
    public List<CaptureItem> Items { get; } = [new("one", "Screen 1", 2560, 1440), new("two", "Screen 2", 1920, 1080)];
    public ConcurrentQueue<SharedView> Started { get; } = [];
    public Action<SharedView> OnStart { get; set; } = _ => { };
    public int Lists { get; private set; }

    public IReadOnlyList<CaptureItem> List(SourceKind kind)
    {
        Lists++;
        return kind == SourceKind.Screens ? Items : [];
    }

    public void Start(SharedView view)
    {
        Started.Enqueue(view);
        OnStart(view);
    }
}
