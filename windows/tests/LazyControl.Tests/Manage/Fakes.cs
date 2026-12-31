using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading.Channels;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

internal static class Limits
{
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public static async Task Until(Func<bool> isTrue, double seconds = 10)
    {
        var end = Environment.TickCount64 + seconds * 1000;
        while (!isTrue())
        {
            Assert.True(Environment.TickCount64 < end, "The condition did not become true in time.");
            await Task.Delay(5);
        }
    }
}

internal sealed class FakePort : IContentPort
{
    private readonly Channel<(string Address, PcMessageType Type, string Json)> _sent =
        Channel.CreateUnbounded<(string, PcMessageType, string)>();
    private volatile IReadOnlyList<RemoteDevice> _devices = [];

    public IReadOnlyList<RemoteDevice> Devices => _devices;
    public OpenFileLink? OpenFiles { get; set; }
    public Action<string, PcMessageType, byte[]> OnSent { get; set; } = (_, _, _) => { };
    public Func<PcMessageType, Task> BeforeSend { get; set; } = _ => Task.CompletedTask;

    public event Action? DevicesChanged;
    public event Action<string, int>? Connected;
    public event Action<string, PcMessage>? Received;
    public event Action<string, int, bool>? ContentChanged;

    public void OpenContent(string address, int look, bool isOpen) => ContentChanged?.Invoke(address, look, isOpen);

    public async Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default)
    {
        await BeforeSend(type);
        if (_devices.All(device => device.Address != address)) throw new IOException("Not connected.");
        OnSent(address, type, content.ToArray());
        _sent.Writer.TryWrite((address, type, Encoding.UTF8.GetString(content.Span)));
    }

    public ConcurrentQueue<bool> Controls { get; private set; } = [];
    public Action BeforeControl { get; set; } = () => { };

    public void SetControl(string address, bool active)
    {
        BeforeControl();
        if (_devices.Any(device => device.Address == address)) Controls.Enqueue(active);
    }

    public void SetFiles(string address, bool on)
    {
    }

    public void Connect(string address, int version)
    {
        Controls = [];
        _devices = [.. _devices.Where(device => device.Address != address), new(address, "Desk")];
        Connected?.Invoke(address, version);
        DevicesChanged?.Invoke();
    }

    public void Disconnect(string address)
    {
        _devices = [.. _devices.Where(device => device.Address != address)];
        DevicesChanged?.Invoke();
    }

    public void Receive(string address, PcMessageType type, string json) => Receive(address, type, Encoding.UTF8.GetBytes(json));

    public void Receive(string address, PcMessageType type, byte[] content) => Received?.Invoke(address, new(type, content));

    public async Task<(string Address, PcMessageType Type, string Json)> NextAsync() =>
        await _sent.Reader.ReadAsync().AsTask().WaitAsync(Limits.Wait);

    public async Task<string> NextJsonAsync() => (await NextAsync()).Json;

    public int CountSent()
    {
        var count = 0;
        while (_sent.Reader.TryRead(out _)) count++;
        return count;
    }

    public async Task StaysSilentAsync()
    {
        await Task.Delay(100);
        Assert.False(_sent.Reader.TryRead(out var message), $"{message} was sent.");
    }
}

internal sealed class FakeMachine : IPcMachine
{
    private int _reads;

    public MachineStatus Status { get; set; } = new(72, true, 45, false, false, ["0a1b2c3d4e5f"]);
    public Exception? Failure { get; set; }
    public Action BeforeCall { get; set; } = () => { };
    public Action BeforeReadEnds { get; set; } = () => { };
    public ConcurrentQueue<string> Calls { get; } = [];
    public int Reads => Volatile.Read(ref _reads);

    public MachineStatus Read()
    {
        Interlocked.Increment(ref _reads);
        var status = Status;
        BeforeReadEnds();
        return status;
    }

    public string Output { get; private set; } = "speakers";
    public Dictionary<string, MachineOutput> Others { get; } = [];

    public MachineOutput? ReadOutput(string? id = null) => id is not null && id != Output ? Others.GetValueOrDefault(id)
        : Status is { Volume: { } volume, Muted: { } muted } ? new(Output, volume, muted) : null;

    public void SetVolume(int volume, string? output = null) => Call($"volume {volume}{Suffix(output)}", () =>
    {
        if (Suffix(output) == "") Status = Status with { Volume = volume };
        else Others[output!] = Others[output!] with { Volume = volume };
    });

    public void SetMuted(bool muted, string? output = null) => Call($"muted {muted}{Suffix(output)}", () =>
    {
        if (Suffix(output) == "") Status = Status with { Muted = muted };
        else Others[output!] = Others[output!] with { Muted = muted };
    });

    public void StartTone() => Call("tone", () => { });

    public void StopTone() => Calls.Enqueue("silence");

    public void Lock() => Call("lock", () => { });

    public void Sleep() => Call("sleep", () => { });

    public void EndWindows(CountdownKind kind) => Call($"end {kind}", () => { });

    public void ChangeOutput(string output, int volume, bool muted)
    {
        Others[Output] = ReadOutput()!;
        Output = output;
        Status = Status with { Volume = volume, Muted = muted };
    }

    private string Suffix(string? output) => output is null || output == Output ? "" : $" on {output}";

    private void Call(string call, Action change)
    {
        BeforeCall();
        if (Failure is not null) throw Failure;
        change();
        Calls.Enqueue(call);
    }
}

internal sealed class TestFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("lazy-control-tests-").FullName;

    public DeviceProfileStore Profiles(string name = "devices.json") => new(System.IO.Path.Combine(Path, name));

    public void Dispose() => Directory.Delete(Path, recursive: true);
}

internal sealed class FakeWake(TimeProvider clock)
{
    private readonly ConcurrentQueue<string> _sent = [];

    public Action BeforeSend { get; set; } = () => { };
    public IReadOnlyList<string> Sent => [.. _sent];

    public WakeSender Sender => new(() =>
    {
        BeforeSend();
        return [new(System.Net.IPAddress.Parse("192.168.1.20"), 24)];
    }, (_, _, packet, _) =>
    {
        _sent.Enqueue(Convert.ToHexStringLower(packet.Span[6..12]));
        return Task.CompletedTask;
    }, clock);
}
