namespace LazyControl.Core;

public delegate FileLink OpenFileLink(string address, Func<PcMessage, Task> send);

public interface IPcPort
{
    IReadOnlyList<RemoteDevice> Devices { get; }
    OpenFileLink? OpenFiles { get; set; }
    event Action? DevicesChanged;
    event Action<string, int>? Connected;
    event Action<string, PcMessage>? Received;
    Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default);
    void SetControl(string address, bool active);
    void SetFiles(string address, bool on);
}

public interface IScreenPort : IPcPort
{
    event Action<string, bool>? ScreenChanged;
    event Action<string>? ScreenFailed;
    IDisposable? HoldScreen(string address);
}

public interface IContentPort : IPcPort
{
    event Action<string, int, bool>? ContentChanged;
}

public sealed class PcPort : IScreenPort, IContentPort
{
    private volatile PcNetwork? _network;

    public PcNetwork? Network => _network;
    public IReadOnlyList<RemoteDevice> Devices => _network?.Devices ?? [];

    public OpenFileLink? OpenFiles { get; set; }

    public event Action? DevicesChanged;
    public event Action<string, int>? Connected;
    public event Action<string, PcMessage>? Received;
    public event Action<string, bool>? ScreenChanged;
    public event Action<string>? ScreenFailed;
    public event Action<string, int, bool>? ContentChanged;

    public void Use(PcNetwork? network)
    {
        if (_network is { } old)
        {
            old.DevicesChanged -= RaiseDevices;
            old.Connected -= RaiseConnected;
            old.Received -= Forward;
            old.ScreenChanged -= RaiseScreen;
            old.ScreenFailed -= RaiseScreenFailed;
            old.ContentChanged -= RaiseContent;
        }
        _network = network;
        if (network is not null)
        {
            network.OpenFiles = OpenFiles;
            network.DevicesChanged += RaiseDevices;
            network.Connected += RaiseConnected;
            network.Received += Forward;
            network.ScreenChanged += RaiseScreen;
            network.ScreenFailed += RaiseScreenFailed;
            network.ContentChanged += RaiseContent;
        }
        RaiseDevices();
    }

    public Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default) =>
        _network?.SendAsync(address, type, content) ?? Task.FromException(new IOException("The link to other PCs is off."));

    public void SetControl(string address, bool active) => _network?.SetControl(address, active);

    public void SetFiles(string address, bool on) => _network?.SetFiles(address, on);

    public IDisposable? HoldScreen(string address) => _network?.HoldScreen(address);

    private void RaiseScreen(string address, bool isOpen) => ScreenChanged?.Invoke(address, isOpen);

    private void RaiseScreenFailed(string address) => ScreenFailed?.Invoke(address);

    private void RaiseContent(string address, int look, bool isOpen) => ContentChanged?.Invoke(address, look, isOpen);

    private void RaiseConnected(string address, int version) => Connected?.Invoke(address, version);

    private void RaiseDevices() => DevicesChanged?.Invoke();

    private void Forward(string address, PcMessage message) => Received?.Invoke(address, message);
}

public sealed class DeviceLinks : IHidLink
{
    private readonly IHidLink _phones;
    private readonly IPcPort _pcs;

    public DeviceLinks(IHidLink phones, IPcPort pcs)
    {
        _phones = phones;
        _pcs = pcs;
        phones.DevicesChanged += RaiseDevices;
        pcs.DevicesChanged += RaiseDevices;
    }

    public IReadOnlyList<RemoteDevice> Devices => [.. _phones.Devices, .. _pcs.Devices];

    public event Action? DevicesChanged;

    public Task SendAsync(string address, byte reportId, byte[] report) => DeviceProfile.IsPcAddress(address)
        ? _pcs.SendAsync(address, PcMessageType.Report, new byte[] { reportId }.Concat(report).ToArray())
        : _phones.SendAsync(address, reportId, report);

    private void RaiseDevices() => DevicesChanged?.Invoke();
}
