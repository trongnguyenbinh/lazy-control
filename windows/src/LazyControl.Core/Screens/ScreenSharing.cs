using System.Security.Cryptography;

namespace LazyControl.Core;

public sealed class ScreenSharing : IDisposable
{
    private const int MaxViews = 4;
    private readonly IScreenPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly IScreenCapture _capture;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, Peer> _peers = [];
    private bool _isOn;
    private bool _isLocked;

    public ScreenSharing(IScreenPort port, DeviceProfileStore profiles, IScreenCapture capture, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _capture = capture;
        _clock = clock;
        port.Connected += Greet;
        port.DevicesChanged += ForgetLost;
        port.Received += Handle;
        port.ScreenChanged += SetOpen;
        port.ScreenFailed += GiveUp;
        profiles.Changed += Refresh;
    }

    public event Action? Changed;

    public bool IsOn
    {
        get
        {
            lock (_gate) return _isOn;
        }
        set
        {
            lock (_gate) _isOn = value;
            Refresh();
        }
    }

    public bool IsLocked
    {
        get
        {
            lock (_gate) return _isLocked;
        }
        set
        {
            lock (_gate) _isLocked = value;
            Refresh();
        }
    }

    public IReadOnlyList<SharedView> Views
    {
        get
        {
            lock (_gate) return Running.ToList();
        }
    }

    private IEnumerable<SharedView> Running => _peers.Values.SelectMany(peer => peer.Views).Where(view => !view.IsEnded);

    public void Stop(string address)
    {
        try
        {
            _profiles.Update(address, profile => profile?.WithSeeingStopped());
        }
        finally
        {
            Refresh();
        }
    }

    public void Dispose()
    {
        _port.Connected -= Greet;
        _port.DevicesChanged -= ForgetLost;
        _port.Received -= Handle;
        _port.ScreenChanged -= SetOpen;
        _port.ScreenFailed -= GiveUp;
        _profiles.Changed -= Refresh;
        List<SharedView> closed;
        lock (_gate)
        {
            closed = _peers.Values.SelectMany(peer => peer.Close(ViewReason.Refused)).ToList();
            _peers.Clear();
        }
        Finish(closed);
    }

    private void Greet(string address, int version)
    {
        var closed = new List<SharedView>();
        lock (_gate)
        {
            if (_peers.Remove(address, out var old)) closed = old.Lose();
            if (version >= PcHello.ScreenVersion && _profiles.For(address) is { IsPc: true, IsPhone: false })
                _peers[address] = new(new(_port, address), new(_port, address));
        }
        Finish(closed);
        Refresh();
    }

    private void ForgetLost()
    {
        var closed = new List<SharedView>();
        lock (_gate)
        {
            var connected = _port.Devices.Select(device => device.Address).ToHashSet();
            foreach (var address in _peers.Keys.Where(address => !connected.Contains(address)).ToList())
            {
                _peers.Remove(address, out var lost);
                closed.AddRange(lost!.Lose());
            }
        }
        Finish(closed);
    }

    private void Refresh()
    {
        var closed = new List<SharedView>();
        lock (_gate)
        {
            foreach (var (address, peer) in _peers)
            {
                var access = AccessFor(address);
                if (access == ScreenAccess.Off) closed.AddRange(peer.Close(RefusalFor(address)));
                foreach (var view in peer.Views) view.SetLocked(_isLocked);
                if (access == peer.Sent) continue;
                peer.Sent = access;
                peer.Answers.PostState(PcMessageType.ScreenState, ScreenMessage.Write(access));
            }
        }
        Finish(closed);
    }

    private void SetOpen(string address, bool isOpen)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer)) return;
            peer.IsOpen = isOpen;
            foreach (var view in peer.Views) view.SetOpen(isOpen);
        }
    }

    private void GiveUp(string address)
    {
        List<SharedView> closed;
        lock (_gate) closed = _peers.TryGetValue(address, out var peer) ? peer.Close(ViewReason.Failed) : [];
        Finish(closed);
    }

    private void Handle(string address, PcMessage message)
    {
        switch (message.Type)
        {
            case PcMessageType.SourcesAsk:
                Answer(address, message.AsSourcesAsk);
                break;
            case PcMessageType.Watch:
                Watch(address, message.AsWatch);
                break;
            case PcMessageType.WatchEnd:
                EndView(address, message.AsView);
                break;
            case PcMessageType.FrameShown:
                var (shown, number) = message.AsFrameShown;
                With(address, shown, view => view.Shown(number));
                break;
            case PcMessageType.FrameAsk:
                With(address, message.AsView, view => view.Ask());
                break;
            case PcMessageType.Point:
                With(address, message.AsPoint.View, _ => { });
                break;
        }
    }

    private void Answer(string address, SourceKind kind)
    {
        Peer? peer;
        bool mayAsk;
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out peer)) return;
            mayAsk = AccessFor(address) == ScreenAccess.Ready;
        }
        var found = mayAsk ? Find(kind) : [];
        lock (_gate)
        {
            if (AccessFor(address) != ScreenAccess.Ready) found = [];
            var items = found.Select(item => ScreenMessage.SourceFor(peer.NumberOf(kind, item.Id), item.Name, item.Width, item.Height))
                .OfType<ScreenSource>().Take(ScreenMessage.MaxItems(kind)).ToList();
            _ = peer.Answers.Post(PcMessageType.Sources, ScreenMessage.Write(new SourceList(kind, items)));
        }
    }

    private IReadOnlyList<CaptureItem> Find(SourceKind kind)
    {
        try
        {
            return _capture.List(kind).DistinctBy(item => item.Id).ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private void Watch(string address, WatchRequest request)
    {
        SharedView view;
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer)) return;
            peer.Count(request.View);
            if (RefusalOf(address, peer, request) is { } refusal)
            {
                _ = peer.Answers.Post(PcMessageType.WatchState, ScreenMessage.Write(new ViewState(request.View, ViewStatus.Ended, Reason: refusal)));
                return;
            }
            var (kind, source) = peer.Sources[request.Source];
            view = new(address, request, kind, source, _profiles.For(address) is { MayControlThisPc: true }, _gate, _port, peer.Answers,
                peer.Pictures, _clock, RaiseChanged);
            peer.Views.Add(view);
            view.SetOpen(peer.IsOpen);
            view.SetLocked(_isLocked);
        }
        RaiseChanged();
        try
        {
            _capture.Start(view);
        }
        catch (Exception)
        {
            view.End(ViewReason.Failed);
        }
    }

    private ViewReason? RefusalOf(string address, Peer peer, WatchRequest request)
    {
        if (AccessFor(address) == ScreenAccess.Off) return RefusalFor(address);
        if (!peer.Sources.ContainsKey(request.Source)) return ViewReason.Closed;
        return Running.Count() >= MaxViews ? ViewReason.Busy : null;
    }

    private void EndView(string address, uint number)
    {
        var closed = new List<SharedView>();
        With(address, number, view =>
        {
            if (view.Close(null)) closed.Add(view);
        });
        Finish(closed);
    }

    private void With(string address, uint number, Action<SharedView> act)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(address, out var peer)) return;
            peer.CheckKnown(number);
            if (peer.Views.Find(view => view.Number == number) is { IsEnded: false } found) act(found);
        }
    }

    private ScreenAccess AccessFor(string address)
    {
        if (!_isOn || _profiles.For(address) is not { MaySeeThisPc: true }) return ScreenAccess.Off;
        return _isLocked ? ScreenAccess.Locked : ScreenAccess.Ready;
    }

    private ViewReason RefusalFor(string address) =>
        _profiles.For(address) is { SeesThisPc: true, SeeingStopped: true } ? ViewReason.Stopped : ViewReason.Refused;

    private void Finish(List<SharedView> closed)
    {
        foreach (var view in closed) view.Finish();
        if (closed.Count > 0) RaiseChanged();
    }

    private void RaiseChanged() => Changed?.Invoke();

    private sealed class Peer(PcOutbox answers, PcOutbox pictures)
    {
        private readonly Dictionary<(SourceKind, string), uint> _numbers = [];
        private uint _highest;

        public PcOutbox Answers { get; } = answers;
        public PcOutbox Pictures { get; } = pictures;
        public Dictionary<uint, (SourceKind Kind, string Id)> Sources { get; } = [];
        public List<SharedView> Views { get; } = [];
        public ScreenAccess? Sent { get; set; }
        public bool IsOpen { get; set; }

        public void Count(uint number)
        {
            if (number <= _highest) throw new InvalidDataException("The number of the view was used before.");
            _highest = number;
            Views.RemoveAll(view => view.IsEnded);
        }

        public void CheckKnown(uint number)
        {
            if (number > _highest) throw new InvalidDataException("There was no view with this number.");
        }

        public uint NumberOf(SourceKind kind, string id)
        {
            if (_numbers.TryGetValue((kind, id), out var known)) return known;
            uint number;
            do number = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint)));
            while (number == 0 || Sources.ContainsKey(number));
            _numbers[(kind, id)] = number;
            Sources[number] = (kind, id);
            return number;
        }

        public List<SharedView> Close(ViewReason? reason) => Views.Where(view => view.Close(reason)).ToList();

        public List<SharedView> Lose()
        {
            var closed = Close(null);
            Answers.Close();
            Pictures.Close();
            return closed;
        }
    }
}
