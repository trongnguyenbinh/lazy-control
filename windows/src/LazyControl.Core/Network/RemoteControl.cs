namespace LazyControl.Core;

public sealed class RemoteControl : IDisposable
{
    private const int TickMs = 15;
    private const int BlockedCheckMs = 500;
    private const int TakeBackDistance = 20;
    private const int TakeBackWindowMs = 500;
    private const int CursorTolerance = 2;
    private static readonly TimeSpan TakeBackLimit = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan GuardTime = TimeSpan.FromSeconds(60);
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly Func<ScreenLayout> _layout;
    private readonly IInputPlayer _player;
    private readonly Func<string, bool> _isFree;
    private readonly TimeProvider _clock;
    private readonly ReportPlayer _reports;
    private readonly RemotePhones _phones;
    private readonly RecentPhone _recent;
    private readonly object _playing = new();
    private readonly object _gate = new();
    private EdgePush _push = new();
    private volatile string? _controller;
    private volatile PhoneInput? _input;
    private object _control = new();
    private Task _told = Task.CompletedTask;
    private ScreenEdge? _edge;
    private long _nextBlockedCheck;
    private long? _controlEnded;
    private bool _isBlocked;
    private bool _isEnding;
    private bool _hasLeft;
    private bool _disposed;
    private long _position;
    private int _userMoved;
    private long _userMovedAt;

    public RemoteControl(IPcPort port, DeviceProfileStore profiles, Func<ScreenLayout> layout, IInputPlayer player,
        Func<string, bool> isFree, TimeProvider? clock = null)
    {
        _port = port;
        _profiles = profiles;
        _layout = layout;
        _player = player;
        _isFree = isFree;
        _clock = clock ?? TimeProvider.System;
        _reports = new(player, () => Environment.TickCount64);
        _phones = new(port, profiles, _clock, (address, type, content) => Send(address, type, content));
        _recent = new(_clock, () => Changed?.Invoke());
        port.Received += Handle;
        port.Connected += Greet;
        port.DevicesChanged += EndWhenGone;
        profiles.Changed += Refresh;
    }

    public string? Controller => _controller;
    public bool IsControlledByPhone => _input is not null;

    public bool IsGuarded
    {
        get
        {
            lock (_gate) return _controller is not null || _controlEnded is { } ended && _clock.GetElapsedTime(ended) < GuardTime;
        }
    }

    public string? PhoneToStop
    {
        get
        {
            lock (_gate)
            {
                if (_controller is { } controller) return _input is null ? null : controller;
                return _recent.Address is { } recent && _profiles.For(recent) is { IsAllowedPhone: true } ? recent : null;
            }
        }
    }

    public event Action? Changed;
    public event Action<string>? PhoneStarted;
    public event Action<StatusMessage>? Notice;

    public bool LocalMoved(int x, int y)
    {
        if (_controller is not { } address || IsControlledByPhone) return false;
        var now = Environment.TickCount64;
        if (now - _userMovedAt > TakeBackWindowMs) _userMoved = 0;
        _userMovedAt = now;
        var (lastX, lastY) = Unpack(Interlocked.Read(ref _position));
        _userMoved += Math.Abs(x - lastX) + Math.Abs(y - lastY);
        Interlocked.Exchange(ref _position, Pack(x, y));
        if (_userMoved < TakeBackDistance) return true;
        _userMoved = 0;
        _ = Task.Run(() => TakeBack(address));
        return true;
    }

    public void SetLocked(bool locked)
    {
        lock (_gate) _phones.IsLocked = locked;
        Refresh();
    }

    public void Reclaim()
    {
        string? phone;
        lock (_gate) phone = _input is null ? null : _controller;
        if (phone is null) TakeBack();
        else Stop(phone);
    }

    public void Stop(string address)
    {
        if (_profiles.For(address) is not { IsPhone: true }) return;
        TakeBack(address);
        Save(address, saved => saved is { IsAllowedPhone: true } ? saved.Stopped() : null);
    }

    public void TakeBack()
    {
        if (Current is { } address) TakeBack(address);
    }

    public void TakeBackAndWait()
    {
        TakeBack();
        Task told;
        lock (_gate) told = _told;
        told.Wait(TakeBackLimit);
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        _port.Received -= Handle;
        _port.Connected -= Greet;
        _port.DevicesChanged -= EndWhenGone;
        _profiles.Changed -= Refresh;
        TakeBackAndWait();
        _recent.Dispose();
    }

    private string? Current
    {
        get
        {
            lock (_gate) return _controller;
        }
    }

    private void Greet(string address, int version)
    {
        lock (_gate) _phones.Greet(address, version);
    }

    private void Handle(string address, PcMessage message)
    {
        if (message.Type is PcMessageType.Enter or PcMessageType.Leave or PcMessageType.Report or PcMessageType.Write
            && _profiles.For(address) is { IsPhone: true } phone)
        {
            HandlePhone(phone, message);
            return;
        }
        switch (message.Type)
        {
            case PcMessageType.Enter:
                Enter(address, message.AsEnter);
                break;
            case PcMessageType.Report:
                var (id, report) = message.AsReport;
                Play(address, id, report);
                break;
            case PcMessageType.Leave:
                End(address, tells: false);
                break;
            case PcMessageType.Place:
                Place(address, message.AsEdge);
                break;
        }
    }

    private void HandlePhone(DeviceProfile phone, PcMessage message)
    {
        var address = phone.Address;
        PhoneInput? started = null;
        object? control = null;
        bool isTooMuch, isFirst = false;
        lock (_gate)
        {
            isTooMuch = _phones.SendsTooMuch(address);
            if (!isTooMuch)
                switch (message.Type)
                {
                    case PcMessageType.Enter:
                        started = EnterPhone(address);
                        if (started is null) break;
                        isFirst = _phones.IsFirstInAWhile(address);
                        control = _control;
                        break;
                    case PcMessageType.Leave when IsGivingInput(address):
                        LeavePhone(address);
                        break;
                    case PcMessageType.Report when IsGivingInput(address):
                        var (id, report) = message.AsReport;
                        isTooMuch = !_input!.Add(id, report);
                        break;
                    case PcMessageType.Write when IsGivingInput(address):
                        isTooMuch = !_input!.Add(message.AsWrite);
                        break;
                }
            isTooMuch &= _phones.StateOf(address) != PhoneState.Off;
        }
        if (isTooMuch)
        {
            Stop(address);
            Notice?.Invoke(new(MessageId.PhoneFlooded, phone.Name));
        }
        if (started is null || control is null) return;
        _ = Task.Run(() => PlayWaitingAsync(started));
        _ = Task.Run(() => WatchAsync(address, control));
        Changed?.Invoke();
        if (isFirst) PhoneStarted?.Invoke(address);
        EndWhenGone();
        Refresh();
    }

    private bool IsGivingInput(string address) => _controller == address && _input is not null && !_isEnding && !_hasLeft;

    private PhoneInput? EnterPhone(string address)
    {
        var isTooSoon = _phones.EntersTooSoon(address);
        var isAccepted = !_disposed && !isTooSoon && !_isEnding && (_controller is null || _controller == address)
            && _phones.StateOf(address) == PhoneState.Ready && _isFree(address);
        Send(address, PcMessageType.EnterReply, [isAccepted ? (byte)1 : (byte)0]);
        if (!isAccepted)
        {
            if (IsGivingInput(address)) LeavePhone(address);
            return null;
        }
        (_isBlocked, _nextBlockedCheck) = (false, 0);
        if (_input is { } running)
        {
            running.AddRelease();
            if (_hasLeft) _port.SetControl(address, true);
            _hasLeft = false;
            return null;
        }
        (_hasLeft, _edge, _control) = (false, null, new());
        Interlocked.Exchange(ref _position, Pack(_player.Cursor.X, _player.Cursor.Y));
        var input = new PhoneInput();
        _input = input;
        _controller = address;
        _recent.Started();
        _port.SetControl(address, true);
        return input;
    }

    private void LeavePhone(string address)
    {
        _hasLeft = true;
        _input!.AddRelease();
        _port.SetControl(address, false);
    }

    private async Task PlayWaitingAsync(PhoneInput input)
    {
        while (_input == input)
        {
            await input.WaitAsync().ConfigureAwait(false);
            while (PlayNext(input)) { }
        }
    }

    private bool PlayNext(PhoneInput input)
    {
        lock (_playing)
        {
            PhoneStep step;
            lock (_gate)
                if (_input != input || _isEnding || !input.TryTake(out step)) return false;
            _reports.UsesVirtualKeys = true;
            Play(step);
            if (step.Kind != PhoneStepKind.Release) return true;
            lock (_gate)
            {
                if (_input != input || _isEnding || !_hasLeft || !input.IsEmpty) return true;
                Forget();
            }
        }
        Changed?.Invoke();
        return false;
    }

    private void Play(PhoneStep step)
    {
        switch (step.Kind)
        {
            case PhoneStepKind.Mouse:
                _reports.PlayMouse(step.Buttons, step.Wheel, step.Pan);
                if (step.Dx != 0 || step.Dy != 0) Move(step.Dx, step.Dy);
                break;
            case PhoneStepKind.Report:
                _reports.Play(step.Id, step.Report);
                break;
            case PhoneStepKind.Text:
                _reports.Type(step.Text);
                break;
            case PhoneStepKind.Release:
                _reports.Release();
                break;
        }
    }

    private void Enter(string address, PcEnter enter)
    {
        var edge = (ScreenEdge?)enter.Edge;
        object control;
        lock (_gate)
            if (_isEnding || _controller is { } other && other != address)
            {
                Send(address, PcMessageType.EnterReply, [0]);
                return;
            }
        lock (_playing)
        lock (_gate)
        {
            var isNew = _controller is null;
            var isAccepted = !_disposed && !_isEnding && (isNew || _controller == address) && IsAllowed(address, _phones.StateOf(address)) && _isFree(address);
            if (isAccepted)
            {
                _reports.Release();
                _reports.UsesVirtualKeys = false;
                _push = new();
                _edge = edge;
                (_isBlocked, _nextBlockedCheck) = (false, 0);
                if (edge is { } side && EntryPoint(address, side, enter.Fraction) is { } point) MoveTo(point.X, point.Y);
                else Interlocked.Exchange(ref _position, Pack(_player.Cursor.X, _player.Cursor.Y));
                _controller = address;
                if (isNew)
                {
                    _control = new();
                    _port.SetControl(address, true);
                }
            }
            Send(address, PcMessageType.EnterReply, [isAccepted ? (byte)1 : (byte)0]);
            if (!isAccepted || !isNew) return;
            control = _control;
        }
        _ = WatchAsync(address, control);
        Changed?.Invoke();
        EndWhenGone();
        Refresh();
    }

    private void Play(string address, byte id, byte[] report)
    {
        lock (_playing)
        {
            lock (_gate)
                if (_controller != address || _input is not null || _isEnding) return;
            var (dx, dy) = _reports.Play(id, report);
            if (dx == 0 && dy == 0 || Move(dx, dy) is not { } edge) return;
            if (edge.Edge == _edge && _layout().IsOuter(edge.Monitor, edge.Edge) && !_reports.HasButtons
                && _push.Feed(edge, Environment.TickCount64))
                Send(address, PcMessageType.Edge, PcMessage.Fraction(edge.Fraction));
        }
    }

    private EdgeHit? Move(int dx, int dy)
    {
        var (x, y) = Unpack(Interlocked.Read(ref _position));
        var cursor = _player.Cursor;
        if (Math.Abs(cursor.X - x) > CursorTolerance || Math.Abs(cursor.Y - y) > CursorTolerance) (x, y) = cursor;
        var layout = _layout();
        var hit = layout.HitAt(x + dx, y + dy);
        if (layout.Nearest(x + dx, y + dy) is { } nearest) MoveTo(nearest.X, nearest.Y);
        return hit;
    }

    private void MoveTo(int x, int y)
    {
        Interlocked.Exchange(ref _position, Pack(x, y));
        _player.MoveTo(x, y);
    }

    private (int X, int Y)? EntryPoint(string address, ScreenEdge edge, double fraction)
    {
        var layout = _layout();
        var monitor = _profiles.For(address) is { Monitor: { } own } profile && profile.Edge == edge && layout.IsOuter(own, edge)
            ? own
            : layout.OuterMost(edge);
        return layout.PointOn(monitor, edge, fraction);
    }

    private void Place(string address, ScreenEdge edge)
    {
        var layout = _layout();
        if (layout.OuterMost(edge) is not { } monitor) return;
        Save(address, saved => saved is { Approved: true, Edge: null } && _profiles.At(monitor, edge) is null
            ? saved.PlacedAt(monitor, edge)
            : null);
    }

    private void Save(string address, Func<DeviceProfile?, DeviceProfile?> change)
    {
        try
        {
            _profiles.Update(address, change);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notice?.Invoke(new(MessageId.SettingsFailed, error.Message));
        }
    }

    private void TakeBack(string address) => End(address, tells: true);

    private void End(string address, bool tells)
    {
        bool isEnding;
        lock (_gate) isEnding = StartEnd(address, tells);
        if (isEnding) FinishEnd();
    }

    private bool StartEnd(string address, bool tells)
    {
        if (_controller != address || _isEnding) return false;
        _isEnding = true;
        if (!_hasLeft) _port.SetControl(address, false);
        if (tells) _told = Send(address, PcMessageType.TakeBack, []);
        return true;
    }

    private void FinishEnd()
    {
        lock (_playing)
        {
            _reports.Release();
            lock (_gate) Forget();
        }
        Changed?.Invoke();
    }

    private void Forget()
    {
        if (_input is not null && _controller is { } phone)
        {
            _recent.Ended(phone);
            _phones.Ended(phone);
        }
        if (_controller is not null) _controlEnded = _clock.GetTimestamp();
        var ended = _input;
        (_controller, _input, _isEnding, _hasLeft) = (null, null, false, false);
        ended?.Wake();
    }

    private void EndWhenGone()
    {
        lock (_gate) _phones.ForgetLost();
        if (_controller is { } address && _port.Devices.All(device => device.Address != address)) End(address, tells: false);
    }

    private void Refresh()
    {
        var isEnding = false;
        lock (_gate)
        {
            var controller = _controller;
            var state = controller is null ? PhoneState.Off : _phones.StateOf(controller);
            if (controller is not null && !IsAllowed(controller, state)) isEnding = StartEnd(controller, tells: true);
            _phones.Tell(controller, state);
        }
        if (isEnding) FinishEnd();
    }

    private bool IsAllowed(string address, PhoneState state) => _input is null
        ? _profiles.For(address) is { MayControlThisPc: true }
        : state == PhoneState.Ready;

    private async Task WatchAsync(string address, object control)
    {
        while (Watch(address, control)) await Task.Delay(TickMs).ConfigureAwait(false);
        while (ReleaseMissedAfterControl()) await Task.Delay(BlockedCheckMs).ConfigureAwait(false);
    }

    private bool Watch(string address, object control)
    {
        bool isChecking;
        lock (_playing)
        {
            lock (_gate)
            {
                if (!IsRunning(control)) return false;
                isChecking = Environment.TickCount64 >= _nextBlockedCheck;
                if (isChecking) _nextBlockedCheck = Environment.TickCount64 + BlockedCheckMs;
            }
            _reports.ReleaseMissed();
            _reports.Repeat();
        }
        if (!isChecking) return true;
        var isBlocked = _player.IsBlocked;
        lock (_gate)
        {
            if (!IsRunning(control)) return false;
            if (isBlocked == _isBlocked || _hasLeft) return true;
            _isBlocked = isBlocked;
            Send(address, PcMessageType.Blocked, [isBlocked ? (byte)1 : (byte)0]);
        }
        return true;
    }

    private bool IsRunning(object control) => _control == control && _controller is not null && !_isEnding;

    private bool ReleaseMissedAfterControl()
    {
        lock (_playing)
        {
            lock (_gate)
                if (_controller is not null || _disposed) return false;
            _reports.ReleaseMissed();
            return _reports.HasMissed;
        }
    }

    private Task Send(string address, PcMessageType type, byte[] content) =>
        _port.SendAsync(address, type, content).ContinueWith(sent => sent.Exception, TaskScheduler.Default);

    private static long Pack(int x, int y) => (long)x << 32 | (uint)y;

    private static (int X, int Y) Unpack(long position) => ((int)(position >> 32), (int)position);
}
