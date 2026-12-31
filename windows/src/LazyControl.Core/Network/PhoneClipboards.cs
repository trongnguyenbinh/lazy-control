namespace LazyControl.Core;

internal sealed class PhoneClipboards : IDisposable
{
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly object _gate = new();
    private readonly Dictionary<string, Phone> _phones = [];
    private volatile bool _isOn;

    public PhoneClipboards(IPcPort port, DeviceProfileStore profiles)
    {
        _port = port;
        _profiles = profiles;
        port.DevicesChanged += ForgetLost;
    }

    public bool IsOn => _isOn;

    public void SetOn(bool on)
    {
        _isOn = on;
        Tell();
    }

    public void Greet(string address, int version)
    {
        lock (_gate)
        {
            if (_phones.Remove(address, out var old)) old.Outbox.Close();
            if (version < PcHello.PhoneVersion || _profiles.For(address) is not { IsPhone: true }) return;
            _phones[address] = new(new(_port, address));
            Tell();
        }
    }

    public void Tell()
    {
        lock (_gate)
            foreach (var (address, phone) in _phones)
            {
                var takes = IsOn && _profiles.For(address) is { Approved: true, SendsClipboard: true };
                if (phone.Told == takes) continue;
                phone.Told = takes;
                phone.Outbox.PostState(PcMessageType.ClipboardOn, [takes ? (byte)1 : (byte)0]);
            }
    }

    public void SetTakes(string address, bool takes)
    {
        lock (_gate)
            if (_phones.GetValueOrDefault(address) is { } phone) phone.Takes = takes;
    }

    public bool MayGet(string address)
    {
        lock (_gate) return IsOn && _phones.GetValueOrDefault(address) is { Takes: true };
    }

    public void Dispose()
    {
        _port.DevicesChanged -= ForgetLost;
        lock (_gate)
        {
            foreach (var phone in _phones.Values) phone.Outbox.Close();
            _phones.Clear();
        }
    }

    private void ForgetLost()
    {
        lock (_gate)
        {
            var connected = _port.Devices.Select(device => device.Address).ToHashSet();
            foreach (var address in _phones.Keys.Where(address => !connected.Contains(address)).ToList())
                if (_phones.Remove(address, out var phone)) phone.Outbox.Close();
        }
    }

    private sealed class Phone(PcOutbox outbox)
    {
        public PcOutbox Outbox => outbox;
        public bool? Told { get; set; }
        public bool Takes { get; set; }
    }
}
