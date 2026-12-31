namespace LazyControl.Core;

public sealed class ActivityRecorder
{
    private readonly ActivityLog _log;
    private readonly ActivityDevices _devices;
    private readonly DeviceProfileStore _profiles;
    private readonly IHidLink _link;
    private readonly object _gate = new();
    private readonly object _filesGate = new();
    private readonly PhoneUses _phoneUses;
    private Dictionary<string, DeviceProfile> _known;
    private HashSet<string> _connected;
    private Dictionary<int, (long Entry, ActivityEvent Event)> _ended = [];
    private bool _isLoaded;
    private string? _target;
    private string? _controller;
    private bool _isPhoneInControl;
    private int _shareNumber;
    private bool _isShareOpen;

    public ActivityRecorder(ActivityLog log, ActivityDevices devices, DeviceProfileStore profiles, IHidLink link, TimeProvider clock)
    {
        _log = log;
        _devices = devices;
        _profiles = profiles;
        _link = link;
        _phoneUses = new(clock, _gate, (address, time) => _log.Add(new(ActivityEvent.ControlledEnded, _devices.Of(address)) { Time = time }));
        _isLoaded = profiles.IsLoaded;
        _known = ReadKnown();
        _connected = ReadConnected();
        profiles.Changed += CompareProfiles;
        link.DevicesChanged += CompareConnections;
    }

    public void Watch(SwitchController controller)
    {
        controller.Entered += address => FollowTarget(controller, address);
        controller.Changed += () => FollowTarget(controller, entered: null);
    }

    public void Watch(RemoteControl remote) => remote.Changed += () =>
    {
        lock (_gate)
        {
            var now = remote.Controller;
            if (now == _controller) return;
            if (_controller is { } ended)
            {
                if (_isPhoneInControl) _phoneUses.Leave(ended);
                else Add(ActivityEvent.ControlledEnded, ended);
            }
            _controller = now;
            _isPhoneInControl = now is not null && _profiles.For(now) is { IsPhone: true };
            if (now is not null && (!_isPhoneInControl || _phoneUses.Begin(now))) Add(ActivityEvent.ControlledBegan, now);
        }
    };

    public void Watch(ManagedPc managed) => managed.Carried += (address, action, time) =>
    {
        if (CarriedEvent(action) is { } what) _log.Add(new(what, _devices.Of(address)) { Time = time ?? default });
    };

    public void Watch(PcManager manager) => manager.Sent += (address, action) =>
    {
        if (SentEvent(action) is { } what) Add(what, address);
    };

    public void Watch(FileSharing files) => files.Changed += () => CompareTransfers(files);

    public void Watch(QuickShare share) => share.Changed += () => CompareShare(share.View);

    public static ActivityEvent EventOf(bool isIncoming, FileExchangeState end) => (isIncoming, end) switch
    {
        (true, FileExchangeState.Done) => ActivityEvent.FilesArrived,
        (true, FileExchangeState.Cancelled) => ActivityEvent.FilesArrivalCancelled,
        (true, _) => ActivityEvent.FilesNotArrived,
        (false, FileExchangeState.Done) => ActivityEvent.FilesSent,
        (false, FileExchangeState.Cancelled) => ActivityEvent.FilesSendingCancelled,
        (false, FileExchangeState.Refused) => ActivityEvent.FilesNotAccepted,
        _ => ActivityEvent.FilesNotSent
    };

    private static ActivityEvent? CarriedEvent(ManageAction action) => action switch
    {
        ManageAction.Lock => ActivityEvent.LockedHere,
        ManageAction.Sleep => ActivityEvent.SleptHere,
        ManageAction.Ring => ActivityEvent.RangHere,
        ManageAction.Restart => ActivityEvent.RestartHere,
        ManageAction.ShutDown => ActivityEvent.ShutDownHere,
        _ => null
    };

    private static ActivityEvent? SentEvent(ManageAction action) => action switch
    {
        ManageAction.Lock => ActivityEvent.LockSent,
        ManageAction.Sleep => ActivityEvent.SleepSent,
        ManageAction.Ring => ActivityEvent.RingSent,
        ManageAction.Restart => ActivityEvent.RestartSent,
        ManageAction.ShutDown => ActivityEvent.ShutDownSent,
        _ => null
    };

    private void CompareProfiles()
    {
        lock (_gate)
        {
            var before = _known;
            var wasLoaded = _isLoaded;
            _known = ReadKnown();
            _isLoaded = _profiles.IsLoaded;
            _phoneUses.EndWhere(address => _known.GetValueOrDefault(address) is not { IsAllowedPhone: true });
            if (!wasLoaded) return;
            foreach (var profile in _known.Values)
            {
                var earlier = before.GetValueOrDefault(profile.Address);
                if (earlier is not { Approved: true })
                {
                    if (profile.Approved) Add(ActivityEvent.Paired, profile.Address);
                }
                else if (profile.Approved) ComparePermissions(earlier, profile);
                else if (!IsRemovedWithNetworkPart(profile.Address, before)) Add(ActivityEvent.Removed, profile.Address);
            }
        }
    }

    private bool IsRemovedWithNetworkPart(string address, Dictionary<string, DeviceProfile> before) =>
        before.Values.Any(network => network.IsJoinedWith(address) && _known.GetValueOrDefault(network.Address) is not { Approved: true });

    private void ComparePermissions(DeviceProfile earlier, DeviceProfile now)
    {
        foreach (var permission in now.PermissionsChangedSince(earlier))
            _log.Add(new(now.Has(permission) ? ActivityEvent.PermissionOn : ActivityEvent.PermissionOff, _devices.Of(now.Address)) { Permission = permission });
    }

    private void CompareConnections()
    {
        lock (_gate)
        {
            var before = _connected;
            _connected = ReadConnected();
            _phoneUses.EndWhere(address => !_connected.Contains(address));
            var devices = before.Union(_connected).Select(_profiles.DeviceOf).OfType<KnownDevice>().DistinctBy(device => device.Address);
            foreach (var device in devices.Where(device => device.IsApproved))
            {
                var isConnected = device.IsConnected(_connected.Contains);
                if (isConnected == device.IsConnected(before.Contains)) continue;
                Add(isConnected ? ActivityEvent.Connected : ActivityEvent.Disconnected, device.Address);
            }
        }
    }

    private void FollowTarget(SwitchController controller, string? entered)
    {
        lock (_gate)
        {
            var target = controller.Target;
            if (target == _target) return;
            if (_target is { } ended) Add(ActivityEvent.ControlEnded, ended);
            _target = target == entered ? target : null;
            if (_target is not null) Add(ActivityEvent.ControlBegan, _target);
        }
    }

    private void CompareTransfers(FileSharing files)
    {
        lock (_filesGate)
        {
            var ended = new Dictionary<int, (long Entry, ActivityEvent Event)>();
            foreach (var exchange in files.Exchanges.Where(exchange => exchange.IsEnded).Reverse())
            {
                var what = EventOf(exchange.IsIncoming, exchange.State);
                if (!_ended.TryGetValue(exchange.Number, out var known)) known = (Listed(exchange, what), what);
                else if (known.Event != what) _log.Correct(known.Entry, what);
                ended[exchange.Number] = (known.Entry, what);
            }
            _ended = ended;
        }
    }

    private long Listed(FileExchangeInfo exchange, ActivityEvent what) => _log.Add(new(what, _devices.Of(exchange.Address))
    {
        Files = exchange.Count, Bytes = exchange.TotalBytes > 0 ? exchange.TotalBytes : null
    });

    private void CompareShare(ShareView view)
    {
        lock (_gate)
        {
            var isOpen = view.Link is not null;
            if (view.Number < _shareNumber || view.Number == _shareNumber && (isOpen || !_isShareOpen)) return;
            if (_isShareOpen) _log.Add(new(ActivityEvent.LinkEnded));
            if (isOpen) _log.Add(new(ActivityEvent.LinkMade) { Files = view.Content is { Text: null } content ? content.Files.Count : null });
            _shareNumber = view.Number;
            _isShareOpen = isOpen;
        }
    }

    private void Add(ActivityEvent what, string address) => _log.Add(new(what, _devices.Of(address)));

    private Dictionary<string, DeviceProfile> ReadKnown() => _profiles.All().ToDictionary(profile => profile.Address);

    private HashSet<string> ReadConnected() => _link.Devices.Select(device => device.Address).ToHashSet();
}
