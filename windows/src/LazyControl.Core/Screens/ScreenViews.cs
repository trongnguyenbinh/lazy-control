namespace LazyControl.Core;

public sealed class ScreenViews : IDisposable
{
    private static readonly TimeSpan StateLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ListLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ViewLimit = TimeSpan.FromSeconds(10);
    private readonly IScreenPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, Peer> _peers = [];

    public ScreenViews(IScreenPort port, DeviceProfileStore profiles, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _clock = clock;
        port.Connected += Greet;
        port.DevicesChanged += ForgetLost;
        port.Received += Handle;
        port.ScreenChanged += SetOpen;
        port.ScreenFailed += GiveUp;
    }

    public event Action<string>? AccessChanged;
    public event Action<string, SourceList>? Listed;

    public ScreenAccess AccessOf(string address)
    {
        lock (_gate) return _peers.GetValueOrDefault(address)?.Access ?? ScreenAccess.Off;
    }

    public bool NeedsUpdate(string address)
    {
        lock (_gate) return _peers.GetValueOrDefault(address) is { IsSilent: true };
    }

    public bool Ask(string address, SourceKind kind)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer) || peer.Access != ScreenAccess.Ready) return false;
            if (peer.Asked is not null && _clock.GetElapsedTime(peer.AskedAt) < ListLimit) return false;
            peer.Asked = kind;
            peer.AskedAt = _clock.GetTimestamp();
            _ = peer.Requests.Post(PcMessageType.SourcesAsk, new[] { (byte)kind });
            return true;
        }
    }

    public ScreenView? Watch(string address, uint source, ScreenQuality quality, bool restore, Action<ScreenFrame> show, Action<ScreenView> changed)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer) || peer.Access != ScreenAccess.Ready) return null;
            peer.Views.RemoveAll(ended => ended.IsEnded);
            var request = new WatchRequest(++peer.Highest, source, quality.Width, quality.Height, quality.Rate, quality.Bits, restore);
            var view = new ScreenView(address, request, peer.IsOpen, _gate, _port, peer.Requests, peer.Reports, show, changed);
            peer.Views.Add(view);
            view.Start(_clock, ViewLimit);
            return view;
        }
    }

    public void Dispose()
    {
        _port.Connected -= Greet;
        _port.DevicesChanged -= ForgetLost;
        _port.Received -= Handle;
        _port.ScreenChanged -= SetOpen;
        _port.ScreenFailed -= GiveUp;
        lock (_gate)
        {
            foreach (var peer in _peers.Values)
            {
                foreach (var view in peer.Views) view.Give(null);
                peer.EndWait();
            }
            _peers.Clear();
        }
    }

    private void Greet(string address, int version)
    {
        var closed = new List<ScreenView>();
        lock (_gate)
        {
            if (_peers.Remove(address, out var old)) closed = old.Lose();
            if (version >= PcHello.ScreenVersion && _profiles.For(address) is { IsPc: true, IsPhone: false })
            {
                var peer = new Peer(new(_port, address), new(_port, address));
                _peers[address] = peer;
                peer.WaitWith(_clock.CreateTimer(_ => MarkSilent(address, peer), null, StateLimit, Timeout.InfiniteTimeSpan));
            }
        }
        Tell(closed);
        AccessChanged?.Invoke(address);
    }

    private void MarkSilent(string address, Peer peer)
    {
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) != peer || peer.Access is not null) return;
            peer.IsSilent = true;
        }
        AccessChanged?.Invoke(address);
    }

    private void ForgetLost()
    {
        var closed = new List<ScreenView>();
        List<string> gone;
        lock (_gate)
        {
            var connected = _port.Devices.Select(device => device.Address).ToHashSet();
            gone = _peers.Keys.Where(address => !connected.Contains(address)).ToList();
            foreach (var address in gone)
            {
                _peers.Remove(address, out var lost);
                closed.AddRange(lost!.Lose());
            }
        }
        Tell(closed);
        foreach (var address in gone) AccessChanged?.Invoke(address);
    }

    private void SetOpen(string address, bool isOpen)
    {
        List<ScreenView> changed;
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer)) return;
            peer.IsOpen = isOpen;
            changed = peer.Views.Where(view => view.SetOpen(isOpen)).ToList();
        }
        Tell(changed);
    }

    private void GiveUp(string address)
    {
        List<ScreenView> closed;
        lock (_gate) closed = _peers.TryGetValue(address, out var peer) ? peer.Views.Where(view => view.Give(ViewReason.Failed)).ToList() : [];
        Tell(closed);
    }

    private void Handle(string address, PcMessage message)
    {
        switch (message.Type)
        {
            case PcMessageType.ScreenState:
                TakeAccess(address, message.AsScreenState);
                break;
            case PcMessageType.Sources:
                TakeSources(address, message.AsSources);
                break;
            case PcMessageType.WatchState:
                var state = message.AsWatchState;
                if (Find(address, state.View, view => view.Take(state)) is { } changed) changed.RaiseChanged();
                break;
            case PcMessageType.Frame:
                var frame = message.AsFrame;
                if (Find(address, frame.View, view => view.Take(frame)) is { } shown) shown.Show(frame);
                break;
        }
    }

    private void TakeAccess(string address, ScreenAccess access)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer)) return;
            peer.EndWait();
            if (peer.Access == access) return;
            peer.Access = access;
            peer.IsSilent = false;
        }
        AccessChanged?.Invoke(address);
    }

    private void TakeSources(string address, SourceList list)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer) || peer.Asked != list.Kind) return;
            peer.Asked = null;
        }
        Listed?.Invoke(address, list);
    }

    private ScreenView? Find(string address, uint number, Predicate<ScreenView> take)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer)) return null;
            if (number > peer.Highest) throw new InvalidDataException("There was no view with this number.");
            return peer.Views.Find(view => view.Number == number) is { } found && take(found) ? found : null;
        }
    }

    private static void Tell(List<ScreenView> views)
    {
        foreach (var view in views) view.RaiseChanged();
    }

    private sealed class Peer(PcOutbox requests, PcOutbox reports)
    {
        private ITimer? _wait;

        public PcOutbox Requests { get; } = requests;
        public PcOutbox Reports { get; } = reports;
        public List<ScreenView> Views { get; } = [];
        public uint Highest { get; set; }
        public ScreenAccess? Access { get; set; }
        public bool IsSilent { get; set; }
        public bool IsOpen { get; set; }
        public SourceKind? Asked { get; set; }
        public long AskedAt { get; set; }

        public void WaitWith(ITimer timer) => _wait = timer;

        public void EndWait() => _wait?.Dispose();

        public List<ScreenView> Lose()
        {
            EndWait();
            var closed = Views.Where(view => view.Close(null)).ToList();
            Requests.Close();
            Reports.Close();
            return closed;
        }
    }
}
