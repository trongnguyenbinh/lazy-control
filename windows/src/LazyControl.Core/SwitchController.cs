namespace LazyControl.Core;

public sealed class SwitchController
{
    private const int MotionIntervalMs = 8;
    private static readonly TimeSpan DefaultSendTimeout = TimeSpan.FromSeconds(2);
    private static readonly (byte Id, byte[] Report)[] Released =
    [
        (Hid.KeyboardId, Hid.Keyboard(Modifiers.None)),
        (Hid.MouseId, Hid.Mouse(MouseButtons.None, 0, 0)),
        (Hid.ConsumerId, Hid.Consumer(0))
    ];

    private readonly IHidLink _link;
    private readonly DeviceProfileStore _profiles;
    private readonly Func<ScreenLayout> _layout;
    private readonly Action<int, int> _moveCursor;
    private readonly Func<int, Task> _delay;
    private readonly TimeSpan _sendTimeout;
    private readonly Func<Task<string?>> _readClipboard;
    private readonly IPcEntrance? _pcs;
    private readonly EventQueue _queue = new();
    private readonly EdgePush _push = new();
    private readonly MotionScaler _scaler = new();
    private volatile DeviceProfile? _active;
    private volatile bool _locked;
    private volatile CrossingKey _crossingKey;
    private volatile bool _calibrating;
    private volatile bool _isBlocked;
    private volatile string? _toldAtEdge;
    private StandingNotice? _standing;
    private StatusMessage? _refusal;
    private PointerModel? _model;

    public SwitchController(IHidLink link, DeviceProfileStore profiles, Func<ScreenLayout> layout,
        Action<int, int> moveCursor, Func<int, Task>? delay = null, TimeSpan? sendTimeout = null,
        Func<Task<string?>>? readClipboard = null, IPcEntrance? pcs = null)
    {
        _link = link;
        _profiles = profiles;
        _layout = layout;
        _moveCursor = moveCursor;
        _delay = delay ?? Task.Delay;
        _sendTimeout = sendTimeout ?? DefaultSendTimeout;
        _readClipboard = readClipboard ?? (() => Task.FromResult<string?>(null));
        _pcs = pcs;
        Router = new InputRouter(_queue.Enqueue);
        if (pcs is null) return;
        pcs.EdgeReached += (address, fraction) => _queue.Enqueue(new(EventKind.EdgeReached, Address: address, Fraction: fraction));
        pcs.TakenBack += address => ReturnFrom(address, _active is { IsPhone: true } ? MessageId.PhoneTakenBack : MessageId.PcTakenBack);
        pcs.Blocked += address =>
        {
            SetBlocked(address, true);
            if (_active is { IsPhone: true } phone && phone.Address == address) Tell(phone, new(MessageId.PhoneBlocked, phone.Name));
            else Report(address, MessageId.PcBlocked);
        };
        pcs.Unblocked += address => SetBlocked(address, false);
        pcs.StatesChanged += () =>
        {
            _toldAtEdge = null;
            EndOutdatedNotice();
        };
    }

    public InputRouter Router { get; }
    public string? Target => _active?.Address;
    public string? TargetName => _active?.Name;
    public DeviceWay? WayInUse => _active is not { } active ? null : active.IsPc ? DeviceWay.Network : DeviceWay.Bluetooth;

    public bool IsBlocked => _isBlocked;

    public bool Locked => _locked;

    public CrossingKey CrossingKey
    {
        get => _crossingKey;
        set => _crossingKey = value;
    }

    public bool Calibrating
    {
        get => _calibrating;
        set => _calibrating = value;
    }

    public event Action? Changed;
    public event Action<string>? Entered;
    public event Action? Reclaimed;
    public event Action<StatusMessage>? Notice;
    public event Action<StatusMessage>? NoticeEnded;
    public event Action<StatusMessage>? EntryRefused;

    public void LocalMoved(int x, int y)
    {
        if (_locked || _calibrating || Router.Dragging || _layout().HitAt(x, y) is not { } hit || !MayCross) return;
        if (!_push.Feed(hit, Environment.TickCount64)) return;
        if (_profiles.DeviceAt(hit.Monitor, hit.Edge)?.PartAtEdge(IsConnected) is not { Approved: true, IsReady: true } profile) return;
        if (IsReady(profile)) _toldAtEdge = null;
        else if (_toldAtEdge == profile.Address || !IsConnected(profile.Address)) return;
        else _toldAtEdge = profile.Address;
        if (!IsConnected(profile.Address)) return;
        _queue.Enqueue(new(EventKind.Enter, Address: profile.Address, Fraction: hit.Fraction));
    }

    public void Enter(string address)
    {
        if (!_calibrating) _queue.Enqueue(new(EventKind.Enter, Address: PartToEnter(address)?.Address ?? address, IsPress: true));
    }

    public DeviceProfile? PartToEnter(string address) => _profiles.DeviceOf(address) is { } device ? PartToEnter(device) : null;

    public void ReturnLocal() => Router.Return();

    public void SetLocked(bool isLocked)
    {
        if (_locked == isLocked) return;
        _locked = isLocked;
        Notice?.Invoke(new(isLocked ? MessageId.PointerLocked : MessageId.PointerUnlocked));
    }

    public Task MoveForCalibrationAsync(string address, int dx, int dy) =>
        _active is null && _profiles.For(address) is { CanBeCalibrated: true } && _link.Devices.Any(device => device.Address == address)
            ? _link.SendAsync(address, Hid.MouseId, Hid.Mouse(MouseButtons.None, dx, dy)).WaitAsync(_sendTimeout)
            : throw new InvalidOperationException("The device cannot be calibrated now.");

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _link.DevicesChanged += OnDevicesChanged;
        _profiles.Changed += OnProfilesChanged;
        try
        {
            while (true)
            {
                var next = await _queue.DequeueAsync(cancellationToken);
                _refusal = null;
                try
                {
                    await HandleAsync(next);
                }
                catch (Exception error)
                {
                    await ReturnAsync();
                    Refuse(new(MessageId.ReturnedAfterError, error.Message));
                }
                if (next.AsksForDevice && _active is null && _refusal is { } reason) EntryRefused?.Invoke(reason);
            }
        }
        catch (OperationCanceledException)
        {
            await LeaveAsync();
        }
        finally
        {
            _link.DevicesChanged -= OnDevicesChanged;
            _profiles.Changed -= OnProfilesChanged;
        }
    }

    private void ReturnFrom(string address, MessageId reason)
    {
        if (Target != address) return;
        Report(address, reason);
        ReturnLocal();
    }

    private void Report(string address, MessageId message)
    {
        if (_active is { } active && active.Address == address) Notice?.Invoke(new(message, active.Name));
    }

    private void SetBlocked(string address, bool isBlocked)
    {
        if (_active is not { IsPhone: true } active || active.Address != address || _isBlocked == isBlocked) return;
        _isBlocked = isBlocked;
        Changed?.Invoke();
        EndOutdatedNotice();
    }

    private void Refuse(StatusMessage reason)
    {
        _refusal = reason;
        Notice?.Invoke(reason);
    }

    private void Refuse(DeviceProfile device, StatusMessage reason)
    {
        _refusal = reason;
        Tell(device, reason);
    }

    private void Tell(DeviceProfile phone, StatusMessage notice)
    {
        Notice?.Invoke(notice);
        Volatile.Write(ref _standing, new(phone, notice));
        EndOutdatedNotice();
    }

    private void EndOutdatedNotice()
    {
        if (Volatile.Read(ref _standing) is not { } standing || Holds(standing)) return;
        if (ReferenceEquals(Interlocked.CompareExchange(ref _standing, null, standing), standing)) NoticeEnded?.Invoke(standing.Notice);
    }

    private bool Holds(StandingNotice standing) => standing.Notice.Id == MessageId.PhoneBlocked
        ? _isBlocked && Target == standing.Phone.Address
        : standing.Notice.Id is MessageId.BluetoothWayMissing or MessageId.NetworkWayMissing
            ? MissingWay(standing.Phone.Address) is { } missing && ReasonOfMissing(missing) == standing.Notice
        : IsConnected(standing.Phone.Address) && ReasonOf(standing.Phone) == standing.Notice;

    private void OnDevicesChanged()
    {
        EndOutdatedNotice();
        if (Target is { } target && !IsConnected(target)) ReturnLocal();
    }

    private void OnProfilesChanged()
    {
        EndOutdatedNotice();
        if (Target is { } target && !MayControl(target)) ReturnLocal();
    }

    private async Task HandleAsync(InputEvent next)
    {
        if (next.IsCancelledByReturn && _queue.ReturnPending) return;
        var active = _active;
        switch (next.Kind)
        {
            case EventKind.Enter when active is null:
                await EnterAsync(next.Address!, next.Fraction);
                break;
            case EventKind.Next:
                await NextAsync();
                break;
            case EventKind.Leave when active is not null:
                await LeaveAsync();
                break;
            case EventKind.Reclaim:
                Reclaimed?.Invoke();
                break;
            case EventKind.ToggleLock:
                SetLocked(!_locked);
                break;
            case EventKind.Rotate when active is { IsCalibrated: true }:
                SaveRotated(active.Address);
                await EnterAsync(active.Address, InputEvent.MidEdge);
                break;
            case EventKind.Keyboard when active is not null:
                await SendInputAsync(Hid.KeyboardId, active.SwapCtrlCmd ? Hid.SwapCtrlCmd(next.Report!) : next.Report!);
                break;
            case EventKind.Consumer when active is not null:
                await SendInputAsync(Hid.ConsumerId, next.Report!);
                break;
            case EventKind.Mouse when active is { IsPhone: true } && next.IsAbandoned:
                break;
            case EventKind.Mouse when active is not null:
                await SendMouseAsync(active, next);
                break;
            case EventKind.Paste when active is not null:
                await (active.IsPhone ? WriteAsync(active) : PasteAsync());
                break;
            case EventKind.EdgeReached when active is not null && active.Address == next.Address && MayCross:
                await ReturnAtAsync(active, next.Fraction);
                break;
        }
    }

    private void SaveRotated(string address)
    {
        try
        {
            _profiles.Update(address, profile => profile?.Rotated());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notice?.Invoke(new(MessageId.SettingsFailed, error.Message));
        }
    }

    private async Task NextAsync()
    {
        var allowed = _link.Devices.Select(device => _profiles.DeviceOf(device.Address)).OfType<KnownDevice>()
            .DistinctBy(device => device.Address).Select(PartToEnter)
            .Where(profile => profile.Approved && IsConnected(profile.Address)).ToList();
        var usable = allowed.Where(IsReady).Select(profile => profile.Address).ToList();
        var next = Target is { } current ? usable.FindIndex(address => _profiles.DeviceOf(address)?.Has(current) == true) + 1 : 0;
        if (next < usable.Count) await EnterAsync(usable[next], InputEvent.MidEdge);
        else if (_active is not null) await LeaveAsync();
        else if (allowed.Find(profile => _pcs?.StateOf(profile.Address) is not null) is { } phone) Refuse(phone, ReasonOf(phone));
        else if (_link.Devices.Select(device => MissingWay(device.Address)).FirstOrDefault(part => part is not null) is { } missing) Refuse(missing, ReasonOfMissing(missing));
        else Refuse(new(MessageId.NoDevice));
    }

    private async Task EnterAsync(string address, double fraction)
    {
        var switching = _active is not null;
        if (switching) await ReleaseAsync();
        var part = _profiles.DeviceOf(address)?.Part(address);
        if (part is { Approved: true } target && IsConnected(address) && !IsReady(target))
        {
            Refuse(target, ReasonOf(target));
            if (switching) GoLocal();
            return;
        }
        if (MissingWay(address) is { Approved: true } missing && missing.Address == address)
        {
            Refuse(missing, ReasonOfMissing(missing));
            GoLocal();
            return;
        }
        if (part is not { Approved: true } profile
            || !IsConnected(address)
            || (switching ? _queue.ReturnPending : !Router.TryCapture(() => !_queue.ReturnPending)))
        {
            GoLocal();
            return;
        }

        _model = null;
        _scaler.Reset();
        _isBlocked = false;
        _active = profile;
        OnDevicesChanged();
        OnProfilesChanged();
        if (_queue.ReturnPending) return;
        if (_layout().Center is { } center) _moveCursor(center.X, center.Y);
        Changed?.Invoke();
        if (profile.IsPc)
        {
            await EnterPcAsync(profile, fraction);
            return;
        }
        Entered?.Invoke(profile.Address);
        if (profile is not { IsCalibrated: true, Edge: { } edge }) return;

        var model = new PointerModel(edge, profile.Width, profile.Height, profile.AwayFactor, profile.ReturnMargin);
        foreach (var step in model.Enter(fraction, Environment.TickCount64))
        {
            if (_queue.ReturnPending || !await SendInputAsync(Hid.MouseId, Hid.Mouse(MouseButtons.None, step.Dx, step.Dy))) return;
            await _delay(step.SettleMs);
        }
        _queue.DropMotion();
        _model = model;
    }

    private async Task EnterPcAsync(DeviceProfile profile, double fraction)
    {
        ScreenEdge? edge = profile.Edge is { } own ? ScreenLayout.Opposite(own) : null;
        var result = await _pcs!.EnterAsync(profile.Address, edge, fraction);
        if (result == EnterResult.Accepted)
        {
            Entered?.Invoke(profile.Address);
            return;
        }
        if (!profile.IsPhone) Refuse(new(MessageId.PcRefused, profile.Name));
        else if (result == EnterResult.TakenBack) Refuse(new(MessageId.PhoneTakenBack, profile.Name));
        else if (IsConnected(profile.Address)) Refuse(profile, ReasonOf(profile));
        else Refuse(new(MessageId.PhoneRefused, profile.Name));
        await ReturnAsync();
    }

    private async Task ReturnAtAsync(DeviceProfile profile, double fraction)
    {
        await ReturnAsync();
        if (profile.Edge is { } edge && _layout().PointOn(profile.Monitor, edge, fraction) is { } point) _moveCursor(point.X, point.Y);
    }

    private async Task SendMouseAsync(DeviceProfile profile, InputEvent next)
    {
        var (dx, dy) = _scaler.Scale(next.Dx, next.Dy, profile.Speed);
        var sign = profile.ReverseScroll ? -1 : 1;
        if (!await SendInputAsync(Hid.MouseId, Hid.Mouse(next.Buttons, dx, dy, next.Wheel * sign, next.Pan * sign))) return;

        if (_model is { } model && model.Move(dx, dy, Environment.TickCount64)
            && next.Buttons == MouseButtons.None && MayCross)
        {
            await ReturnAtAsync(profile, model.Fraction);
            return;
        }
        if (dx != 0 || dy != 0) await _delay(MotionIntervalMs);
    }

    private bool PasteInterrupted => !Router.Remote || _queue.SwitchPending;

    private async Task<string?> ReadTextAsync()
    {
        string? text;
        try
        {
            text = await _readClipboard().WaitAsync(_sendTimeout);
        }
        catch (Exception)
        {
            Notice?.Invoke(new(MessageId.PasteFailed));
            return null;
        }

        if (PasteInterrupted) return null;
        if (!string.IsNullOrEmpty(text)) return text;
        Notice?.Invoke(new(MessageId.PasteEmpty));
        return null;
    }

    private async Task PasteAsync()
    {
        if (await ReadTextAsync() is not { } text) return;
        var reports = TextTyper.ReportsFor(text, out var skipped);
        var cut = text.Length > TextTyper.MaxCharacters;
        if (cut)
            Notice?.Invoke(skipped > 0
                ? new(MessageId.PasteCutAndSkipped, skipped.ToString())
                : new(MessageId.PasteCut, TextTyper.MaxCharacters.ToString()));
        foreach (var report in reports)
        {
            if (PasteInterrupted || !await SendInputAsync(Hid.KeyboardId, report)) return;
            await _delay(MotionIntervalMs);
        }
        if (skipped > 0 && !cut) Notice?.Invoke(new(MessageId.PasteSkipped, skipped.ToString()));
    }

    private async Task WriteAsync(DeviceProfile phone)
    {
        var state = _pcs!.StateOf(phone.Address);
        if (state is { IsMouseOnly: true }) Notice?.Invoke(new(MessageId.PhoneMouseOnly));
        if (state is not { CanType: true }) return;
        if (await ReadTextAsync() is not { } copied) return;
        var text = PhoneText.Clean(copied, out var isCut);
        if (text.Length == 0)
        {
            Notice?.Invoke(new(MessageId.PasteEmpty));
            return;
        }
        if (!await SendInputAsync(Hid.KeyboardId, Hid.Keyboard(Modifiers.None)) || PasteInterrupted) return;
        var result = await _pcs.WriteAsync(phone.Address, text).WaitAsync(_sendTimeout);
        if (result == WriteResult.MouseOnly && !PasteInterrupted) Notice?.Invoke(new(MessageId.PhoneMouseOnly));
        if (result == WriteResult.Sent && isCut) Notice?.Invoke(new(MessageId.PasteCut, PhoneText.MaxLength.ToString()));
    }

    private Task ReturnAsync()
    {
        if (!_queue.ReturnPending) ReturnLocal();
        return LeaveAsync();
    }

    private async Task LeaveAsync()
    {
        Router.SetRemote(false);
        if (_active is not null) await ReleaseAsync();
        GoLocal();
    }

    private async Task ReleaseAsync()
    {
        var address = _active!.Address;
        if (_active.IsPhone || !IsConnected(address))
        {
            if (_active.IsPc) await LeavePcAsync(address);
            return;
        }
        string? failure = null;
        foreach (var (id, report) in Released)
        {
            try
            {
                await SendAsync(id, report);
            }
            catch (Exception error)
            {
                failure ??= error.Message;
            }
        }
        if (failure is not null) Notice?.Invoke(new(MessageId.ReleaseFailed, failure));
        if (_active.IsPc) await LeavePcAsync(address);
    }

    private async Task LeavePcAsync(string address)
    {
        try
        {
            await _pcs!.LeaveAsync(address).WaitAsync(_sendTimeout);
        }
        catch (Exception error) when (error is IOException or TimeoutException or ObjectDisposedException or OperationCanceledException)
        {
            return;
        }
    }

    private void GoLocal()
    {
        _model = null;
        _active = null;
        _isBlocked = false;
        Router.SetRemote(false);
        Changed?.Invoke();
        EndOutdatedNotice();
    }

    private async Task<bool> SendInputAsync(byte reportId, byte[] report)
    {
        if (!MayControl(_active!.Address))
        {
            await ReturnAsync();
            return false;
        }
        await SendAsync(reportId, report);
        return true;
    }

    private bool MayCross => !_locked && Router.Holds(_crossingKey);

    private bool IsConnected(string address) => _link.Devices.Any(device => device.Address == address);

    private DeviceProfile PartToEnter(KnownDevice device) =>
        device.PartToEnter(IsConnected, address => IsConnected(address) && _pcs?.StateOf(address) is { IsReady: true });

    private DeviceProfile? MissingWay(string address) => _profiles.DeviceOf(address)?.MissingWay(IsConnected);

    private bool MayControl(string address) => _profiles.For(address) is { Approved: true };

    private bool IsReady(DeviceProfile profile) => !profile.IsPhone || _pcs?.StateOf(profile.Address) is { IsReady: true };

    private StatusMessage ReasonOf(DeviceProfile phone) => new(_pcs?.StateOf(phone.Address)?.Known switch
    {
        PhoneState.Ready => MessageId.PhoneRefused,
        PhoneState.Locked => MessageId.PhoneLocked,
        _ => MessageId.PhoneControlOff
    }, phone.Name);

    private static StatusMessage ReasonOfMissing(DeviceProfile part) =>
        new(part.IsPc ? MessageId.NetworkWayMissing : MessageId.BluetoothWayMissing, part.Name);

    private Task SendAsync(byte reportId, byte[] report) =>
        _link.SendAsync(_active!.Address, reportId, report).WaitAsync(_sendTimeout);

    private sealed record StandingNotice(DeviceProfile Phone, StatusMessage Notice);
}
