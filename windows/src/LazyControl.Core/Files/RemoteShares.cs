namespace LazyControl.Core;

public sealed class RemoteShares : IDisposable
{
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(5);
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, ShareOffer> _offers = [];
    private readonly Dictionary<string, ITimer> _waiting = [];
    private bool _isDisposed;

    public RemoteShares(IPcPort port, DeviceProfileStore profiles, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _clock = clock;
        port.Connected += Greet;
        port.DevicesChanged += StopWaiting;
        port.Received += Handle;
        profiles.Changed += ForgetRemoved;
    }

    public event Action<string>? Changed;

    public ShareOffer? For(string address)
    {
        lock (_gate) return _offers.GetValueOrDefault(address);
    }

    public void Dispose()
    {
        _port.Connected -= Greet;
        _port.DevicesChanged -= StopWaiting;
        _port.Received -= Handle;
        _profiles.Changed -= ForgetRemoved;
        lock (_gate)
        {
            _isDisposed = true;
            foreach (var address in _waiting.Keys.ToList()) EndWait(address);
            _offers.Clear();
        }
    }

    private void Greet(string address, int version)
    {
        lock (_gate)
        {
            if (_isDisposed) return;
            if (version >= PcHello.ShareVersion)
            {
                EndWait(address);
                ITimer? timer = null;
                timer = _clock.CreateTimer(_ => GiveUp(address, timer!), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                _waiting[address] = timer;
                timer.Change(AnswerLimit, Timeout.InfiniteTimeSpan);
                return;
            }
        }
        Set(address, null);
    }

    private void GiveUp(string address, ITimer timer)
    {
        lock (_gate)
        {
            if (_waiting.GetValueOrDefault(address) != timer) return;
            EndWait(address);
            if (!_offers.Remove(address)) return;
        }
        Changed?.Invoke(address);
    }

    private void Handle(string address, PcMessage message)
    {
        if (message.Type != PcMessageType.Share || !IsPaired(address)) return;
        Set(address, message.AsShare);
    }

    private void Set(string address, ShareOffer? offer)
    {
        lock (_gate)
        {
            EndWait(address);
            if (_isDisposed || _offers.GetValueOrDefault(address) == offer) return;
            if (offer is null) _offers.Remove(address);
            else _offers[address] = offer;
        }
        Changed?.Invoke(address);
    }

    private void StopWaiting()
    {
        lock (_gate)
        {
            var connected = _port.Devices.Select(device => device.Address).ToHashSet();
            foreach (var address in _waiting.Keys.Where(address => !connected.Contains(address)).ToList()) EndWait(address);
        }
    }

    private void ForgetRemoved()
    {
        List<string> removed;
        lock (_gate) removed = _offers.Keys.Where(address => !IsPaired(address)).ToList();
        foreach (var address in removed) Set(address, null);
    }

    private bool IsPaired(string address) => _profiles.For(address) is { IsPc: true, IsPhone: false, Approved: true };

    private void EndWait(string address)
    {
        if (_waiting.Remove(address, out var timer)) timer.Dispose();
    }
}
