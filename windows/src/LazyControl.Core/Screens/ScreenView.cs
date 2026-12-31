namespace LazyControl.Core;

public sealed record ScreenQuality(int Width, int Height, int Rate, int Bits)
{
    public static readonly ScreenQuality Sharp = new(2560, 1600, 30, 40_000);
    public static readonly ScreenQuality Balanced = new(1920, 1080, 60, 20_000);
    public static readonly ScreenQuality LowData = new(1280, 720, 30, 4_000);
}

public sealed class ScreenView
{
    private readonly WatchRequest _request;
    private readonly object _gate;
    private readonly IScreenPort _port;
    private readonly PcOutbox _requests;
    private readonly PcOutbox _reports;
    private readonly Action<ScreenFrame> _show;
    private readonly Action<ScreenView> _changed;
    private IDisposable? _hold;
    private ITimer? _wait;
    private ViewState? _state;
    private uint _lastPicture;
    private bool _hasPicture;
    private bool _isOpen;
    private bool _isEnded;

    internal ScreenView(string address, WatchRequest request, bool isOpen, object gate, IScreenPort port, PcOutbox requests, PcOutbox reports,
        Action<ScreenFrame> show, Action<ScreenView> changed)
    {
        Address = address;
        _request = request;
        _isOpen = isOpen;
        _gate = gate;
        _port = port;
        _requests = requests;
        _reports = reports;
        _show = show;
        _changed = changed;
    }

    public string Address { get; }

    public ViewState? State
    {
        get
        {
            lock (_gate) return _state;
        }
    }

    public bool IsEnded
    {
        get
        {
            lock (_gate) return _isEnded;
        }
    }

    public bool IsWaiting
    {
        get
        {
            lock (_gate) return !_isEnded && !_isOpen;
        }
    }

    internal uint Number => _request.View;

    public void End()
    {
        lock (_gate) Give(null);
    }

    public void Handled(uint number)
    {
        lock (_gate)
            if (!_isEnded && _hasPicture && number > 0 && number <= _lastPicture)
                _ = _reports.Post(PcMessageType.FrameShown, ScreenMessage.WriteShown(Number, number));
    }

    public void AskAlone()
    {
        lock (_gate)
            if (!_isEnded && _hasPicture) _ = _reports.Post(PcMessageType.FrameAsk, ScreenMessage.WriteNumber(Number));
    }

    public void Fail()
    {
        lock (_gate)
            if (!Give(ViewReason.Failed)) return;
        RaiseChanged();
    }

    internal void Start(TimeProvider clock, TimeSpan limit)
    {
        _ = _requests.Post(PcMessageType.Watch, ScreenMessage.Write(_request));
        _wait = clock.CreateTimer(_ => GiveUpWaiting(), null, limit, Timeout.InfiniteTimeSpan);
    }

    internal bool Take(ViewState state)
    {
        if (_isEnded) return false;
        if (state.Status == ViewStatus.Ended) return state.Reason == ViewReason.Failed ? Give(state.Reason) : Close(state.Reason);
        if (state.Status == ViewStatus.Live && !_request.Allows(state.Width, state.Height)) return Give(ViewReason.Failed);
        _wait?.Dispose();
        _hold ??= _port.HoldScreen(Address);
        _state = state;
        return true;
    }

    internal bool Take(ScreenFrame frame)
    {
        if (_isEnded) return false;
        if (frame.Number <= _lastPicture) throw new InvalidDataException("The number of the picture was used before.");
        _lastPicture = frame.Number;
        _hasPicture = true;
        return true;
    }

    internal bool SetOpen(bool isOpen)
    {
        _isOpen = isOpen;
        _hasPicture = false;
        return !_isEnded;
    }

    internal bool Give(ViewReason? reason)
    {
        if (!Close(reason)) return false;
        _ = _requests.Post(PcMessageType.WatchEnd, ScreenMessage.WriteNumber(Number));
        return true;
    }

    internal bool Close(ViewReason? reason)
    {
        if (_isEnded) return false;
        _isEnded = true;
        _state = new(Number, ViewStatus.Ended, Reason: reason);
        _wait?.Dispose();
        _hold?.Dispose();
        return true;
    }

    internal void Show(ScreenFrame frame) => _show(frame);

    internal void RaiseChanged() => _changed(this);

    private void GiveUpWaiting()
    {
        lock (_gate)
            if (_state is not null || !Give(ViewReason.Failed)) return;
        RaiseChanged();
    }
}
