namespace LazyControl.Core;

public sealed class ShareOffers : IDisposable
{
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(1);
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly SharedFolder _shared;
    private readonly string _computer;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, Peer> _peers = [];

    public ShareOffers(IPcPort port, DeviceProfileStore profiles, SharedFolder shared, string computer, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _shared = shared;
        _computer = computer;
        _clock = clock;
        port.Connected += Greet;
        port.DevicesChanged += ForgetLost;
        shared.Changed += Refresh;
        profiles.Changed += RemoveUnpaired;
        RemoveUnpaired();
    }

    public void Dispose()
    {
        _port.Connected -= Greet;
        _port.DevicesChanged -= ForgetLost;
        _shared.Changed -= Refresh;
        _profiles.Changed -= RemoveUnpaired;
        lock (_gate)
        {
            foreach (var peer in _peers.Values) peer.Close();
            _peers.Clear();
        }
    }

    private void Greet(string address, int version)
    {
        lock (_gate)
        {
            if (_peers.Remove(address, out var old)) old.Close();
            if (version < PcHello.ShareVersion) return;
            _peers[address] = new(new(_port, address));
            Refresh(address, _peers[address]);
        }
    }

    private void ForgetLost()
    {
        lock (_gate)
        {
            var connected = _port.Devices.Select(device => device.Address).ToHashSet();
            foreach (var address in _peers.Keys.Where(address => !connected.Contains(address)).ToList())
            {
                _peers.Remove(address, out var lost);
                lost!.Close();
            }
        }
    }

    private void RemoveUnpaired()
    {
        if (_profiles.IsIncomplete) return;
        foreach (var device in _shared.Devices.Where(device => device.PcId is { } id && !MayGet(id)))
        {
            try
            {
                _shared.Remove(device.Account);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
        Refresh();
    }

    private void Refresh()
    {
        lock (_gate)
            foreach (var (address, peer) in _peers) Refresh(address, peer);
    }

    private void Refresh(string address, Peer peer)
    {
        var wanted = OfferFor(address);
        if (wanted == peer.Sent) return;
        if (wanted is not null)
        {
            if (peer.IsWaiting) return;
            var wait = peer.SentAt is { } sentAt ? Gap - _clock.GetElapsedTime(sentAt) : TimeSpan.Zero;
            if (wait > TimeSpan.Zero)
            {
                peer.WaitWith(_clock.CreateTimer(_ => SendLater(address, peer), null, wait, Timeout.InfiniteTimeSpan));
                return;
            }
            peer.SentAt = _clock.GetTimestamp();
        }
        peer.Sent = wanted;
        peer.Outbox.PostState(PcMessageType.Share, ShareMessage.Write(wanted));
    }

    private void SendLater(string address, Peer peer)
    {
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) != peer) return;
            peer.EndWait();
            Refresh(address, peer);
        }
    }

    private ShareOffer? OfferFor(string address) =>
        MayGet(address) && _shared.AccessFor(address) is { } access
        && new ShareOffer(SharedFolder.Name, access.Right, $@"{_computer}\{access.Account}", access.Password) is { IsValid: true } offer ? offer : null;

    private bool MayGet(string address) => _profiles.For(address) is { IsPc: true, IsPhone: false, Approved: true };

    private sealed class Peer(PcOutbox outbox)
    {
        private ITimer? _wait;

        public PcOutbox Outbox { get; } = outbox;
        public ShareOffer? Sent { get; set; }
        public long? SentAt { get; set; }
        public bool IsWaiting => _wait is not null;

        public void WaitWith(ITimer timer) => _wait = timer;

        public void EndWait()
        {
            _wait?.Dispose();
            _wait = null;
        }

        public void Close()
        {
            EndWait();
            Outbox.Close();
        }
    }
}
