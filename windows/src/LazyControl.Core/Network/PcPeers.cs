namespace LazyControl.Core;

internal sealed class PcPeers : IDisposable
{
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly object _gate = new();
    private readonly Dictionary<string, PcOutbox> _outboxes = [];

    public PcPeers(IPcPort port, DeviceProfileStore profiles)
    {
        _port = port;
        _profiles = profiles;
        port.Connected += Greet;
        port.DevicesChanged += ForgetLost;
    }

    public event Action<string, PcOutbox>? Began;
    public event Action<string>? Ended;

    public void Dispose()
    {
        _port.Connected -= Greet;
        _port.DevicesChanged -= ForgetLost;
        End(_ => true);
    }

    private void Greet(string address, int version)
    {
        End(known => known == address);
        if (version < PcHello.NoticesVersion || _profiles.For(address) is not { IsPc: true }) return;
        var outbox = new PcOutbox(_port, address);
        lock (_gate) _outboxes[address] = outbox;
        Began?.Invoke(address, outbox);
    }

    private void ForgetLost()
    {
        var connected = _port.Devices.Select(device => device.Address).ToHashSet();
        End(address => !connected.Contains(address));
    }

    private void End(Func<string, bool> isLost)
    {
        List<string> lost;
        lock (_gate)
        {
            lost = [.. _outboxes.Keys.Where(isLost)];
            foreach (var address in lost)
                if (_outboxes.Remove(address, out var outbox)) outbox.Close();
        }
        foreach (var address in lost) Ended?.Invoke(address);
    }
}
