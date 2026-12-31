using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

internal sealed class PhonePeer(PcIdentity identity, int port, string kind = "phone") : IPcPort, IDisposable
{
    private readonly string _token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    private readonly CancellationTokenSource _stop = new();
    private readonly List<PcChannel> _channels = [];
    private PcChannel? _control;
    private PcChannel? _data;
    private int _openedFiles;

    public string PcAddress { get; private set; } = "";
    public string Address => DeviceProfile.PcAddress(identity.Id);
    public ConcurrentQueue<PcMessage> Heard { get; } = [];
    public bool IsConnected { get; private set; }
    public IReadOnlyList<RemoteDevice> Devices => IsConnected ? [new(PcAddress, "Desk")] : [];
    public OpenFileLink? OpenFiles { get; set; }

    public event Action? DevicesChanged;
    public event Action<string, int>? Connected;
    public event Action<string, PcMessage>? Received;

    public async Task ConnectAsync()
    {
        _openedFiles = 0;
        _control = await OpenAsync(PcPurpose.Session);
        _data = await OpenAsync(PcPurpose.Data);
        PcAddress = DeviceProfile.PcAddress(_control.PeerId);
        IsConnected = true;
        Connected?.Invoke(PcAddress, 4);
        _ = ListenAsync(_control);
        _ = ListenAsync(_data);
    }

    public void LoseSession() => _control!.Dispose();

    public Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default) =>
        (type is PcMessageType.Text or PcMessageType.Picture ? _data! : _control!).SendAsync(type, content, _stop.Token);

    public Task SendJsonAsync(PcMessageType type, string json) => SendAsync(PcAddress, type, Encoding.UTF8.GetBytes(json));

    public void SetControl(string address, bool active)
    {
    }

    public void SetFiles(string address, bool on)
    {
        if (on && Interlocked.Exchange(ref _openedFiles, 1) == 0) _ = Task.Run(RunFilesAsync);
    }

    public void Dispose()
    {
        _stop.Cancel();
        lock (_channels)
            foreach (var channel in _channels) channel.Dispose();
    }

    private async Task RunFilesAsync()
    {
        var files = await OpenAsync(PcPurpose.Files);
        using var link = OpenFiles!(PcAddress, message => files.SendAsync(message.Type, message.Content, _stop.Token));
        while (true) link.Handle(await files.ReceiveAsync(_stop.Token));
    }

    private async Task ListenAsync(PcChannel channel)
    {
        try
        {
            while (true)
            {
                var message = await channel.ReceiveAsync(_stop.Token);
                if (message.Type == PcMessageType.Alive) continue;
                Heard.Enqueue(message);
                Received?.Invoke(PcAddress, message);
            }
        }
        catch (Exception)
        {
            if (channel != _control && channel != _data) return;
            IsConnected = false;
            DevicesChanged?.Invoke();
        }
    }

    private async Task<PcChannel> OpenAsync(PcPurpose purpose)
    {
        using var timeout = new CancellationTokenSource(Limits.Wait);
        var channel = await PcChannel.ConnectAsync("127.0.0.1", port, identity, timeout.Token);
        lock (_channels) _channels.Add(channel);
        var name = purpose.ToString().ToLowerInvariant();
        var hello = $$"""{"version":4,"name":"Phone","purpose":"{{name}}","session":"{{_token}}","kind":"{{kind}}"}""";
        await channel.SendAsync(PcMessageType.Hello, Encoding.UTF8.GetBytes(hello), timeout.Token);
        var answer = await channel.ReceiveHelloAsync(timeout.Token);
        Assert.Equal((4, purpose, DeviceKind.Pc), (answer.Version, answer.Purpose, answer.Kind));
        return channel;
    }
}
