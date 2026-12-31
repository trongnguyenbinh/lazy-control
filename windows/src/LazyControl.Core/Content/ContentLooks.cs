namespace LazyControl.Core;

public enum ContentStatus { SwitchOff, NotConnected, Waiting, NeedsUpdate, Off, None, Missing, Locked, Connecting, Reconnecting, Some, Ready }

public sealed record ContentView(ContentStatus Status, bool CanRetry = false);

public sealed class ContentLooks : IDisposable
{
    private static readonly TimeSpan LeaveSpan = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RetrySpan = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StateSpan = TimeSpan.FromSeconds(5);
    private readonly IContentPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly TimeProvider _clock;
    private readonly PcPeers _peers;
    private readonly object _gate = new();
    private readonly Dictionary<string, Viewed> _phones = [];
    private readonly HashSet<string> _outdated = [];
    private string? _visible;
    private bool _isOn;
    private bool _isLocked;

    public ContentLooks(IContentPort port, DeviceProfileStore profiles, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _clock = clock;
        _peers = new(port, profiles);
        _peers.Began += Begin;
        _peers.Ended += End;
        port.Connected += CheckVersion;
        port.DevicesChanged += ForgetLost;
        port.Received += Receive;
        port.ContentChanged += SetConnected;
    }

    public event Action? Changed;

    public ContentView For(string address)
    {
        lock (_gate)
        {
            if (!_isOn) return new(ContentStatus.SwitchOff);
            return _phones.GetValueOrDefault(address)?.View ?? new(_outdated.Contains(address) ? ContentStatus.NeedsUpdate : ContentStatus.NotConnected);
        }
    }

    public void SetOn(bool isOn) => Change(() => _isOn = isOn);

    public void SetLocked(bool isLocked) => Change(() => _isLocked = isLocked);

    public void SetVisible(string? address) => Change(() => _visible = address);

    public void Retry(string address) => Change(() =>
    {
        if (_phones.GetValueOrDefault(address) is { View.CanRetry: true } phone) phone.BeginLook();
    });

    public void Dispose()
    {
        _port.Connected -= CheckVersion;
        _port.DevicesChanged -= ForgetLost;
        _port.Received -= Receive;
        _port.ContentChanged -= SetConnected;
        _peers.Dispose();
    }

    private bool IsApprovedPhone(string address) => _profiles.For(address) is { IsPhone: true, Approved: true };

    private void CheckVersion(string address, int version)
    {
        var isOutdated = version < PcHello.ContentVersion && IsApprovedPhone(address);
        Change(() =>
        {
            if (isOutdated) _outdated.Add(address);
            else _outdated.Remove(address);
        });
    }

    private void ForgetLost()
    {
        var connected = _port.Devices.Select(device => device.Address).ToHashSet();
        Change(() => _outdated.IntersectWith(connected));
    }

    private void Begin(string address, PcOutbox outbox)
    {
        if (!IsApprovedPhone(address)) return;
        Change(() => _phones[address] = new(_clock, outbox, () => Change(() => { })));
    }

    private void End(string address) => Change(() =>
    {
        if (_phones.Remove(address, out var phone)) phone.Dispose();
    });

    private void Receive(string address, PcMessage message)
    {
        if (message.Type != PcMessageType.ContentState) return;
        var state = message.AsContentState;
        Change(() => _phones.GetValueOrDefault(address)?.SetState(state));
    }

    private void SetConnected(string address, int look, bool isOpen) => Change(() => _phones.GetValueOrDefault(address)?.SetConnected(look, isOpen));

    private void Change(Action change)
    {
        bool hasChanged;
        lock (_gate)
        {
            var before = (_isOn, _outdated.Count);
            change();
            hasChanged = before != (_isOn, _outdated.Count) | _phones.Count(phone => phone.Value.Update(_isOn && !_isLocked, _visible == phone.Key)) > 0;
        }
        if (hasChanged) Changed?.Invoke();
    }

    private sealed class Viewed : IDisposable
    {
        private readonly TimeProvider _clock;
        private readonly PcOutbox _outbox;
        private readonly ITimer _timer;
        private readonly LookNumber _look = new();
        private readonly long _began;
        private ContentState? _state;
        private long? _left;
        private long? _lost;
        private bool _wasConnected;
        private int _told;

        public Viewed(TimeProvider clock, PcOutbox outbox, Action expire)
        {
            _clock = clock;
            _outbox = outbox;
            _began = clock.GetTimestamp();
            _timer = clock.CreateTimer(_ => expire(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        public ContentView? View { get; private set; }

        public void SetState(ContentState state) => _state = state;

        public void SetConnected(int look, bool isOpen)
        {
            if (look != _look.Value) return;
            _lost = isOpen ? null : _clock.GetTimestamp();
            _wasConnected |= isOpen;
        }

        public void BeginLook()
        {
            if (_look.TryBegin()) _lost = _clock.GetTimestamp();
        }

        public bool Update(bool isAllowed, bool isVisible)
        {
            _left = isVisible ? null : _left ?? _clock.GetTimestamp();
            var isLooking = _look.Value != 0;
            if (isLooking && (!isAllowed || _state is not { IsOpen: true } || HasPassed(_left, LeaveSpan))) EndLook();
            else if (!isLooking && isAllowed && isVisible && _state is { IsUsable: true }) BeginLook();
            if (_told != _look.Value) _outbox.PostState(PcMessageType.ContentOn, PcMessage.Number(_told = _look.Value));
            _timer.Change(NextCheck() ?? Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            var before = View;
            View = new(StatusNow(), _look.Value != 0 && HasPassed(_lost, RetrySpan));
            return before != View;
        }

        public void Dispose() => _timer.Dispose();

        private void EndLook()
        {
            _look.End();
            _lost = null;
            _wasConnected = false;
        }

        private ContentStatus StatusNow() => _state?.Photos switch
        {
            null => HasPassed(_began, StateSpan) ? ContentStatus.NeedsUpdate : ContentStatus.Waiting,
            AreaState.Off => ContentStatus.Off,
            AreaState.None => ContentStatus.None,
            AreaState.Missing => ContentStatus.Missing,
            AreaState.Locked => ContentStatus.Locked,
            _ when _look.Value == 0 || _lost is not null => _wasConnected ? ContentStatus.Reconnecting : ContentStatus.Connecting,
            AreaState.Some => ContentStatus.Some,
            _ => ContentStatus.Ready
        };

        private bool HasPassed(long? since, TimeSpan span) => since is { } start && _clock.GetElapsedTime(start) >= span;

        private TimeSpan? NextCheck()
        {
            var waits = new[]
            {
                _state is null ? Left(_began, StateSpan) : null,
                _look.Value != 0 ? Left(_left, LeaveSpan) : null,
                _look.Value != 0 ? Left(_lost, RetrySpan) : null
            };
            return waits.Min();
        }

        private TimeSpan? Left(long? since, TimeSpan span) =>
            since is { } start && span - _clock.GetElapsedTime(start) is var left && left > TimeSpan.Zero ? left : null;
    }
}
