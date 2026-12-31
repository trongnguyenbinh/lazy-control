namespace LazyControl.Core;

public sealed class ManagedPc : IDisposable
{
    private const int MaxCommands = 20;
    private static readonly TimeSpan CommandWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RingLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LockLimit = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan EndingLimit = TimeSpan.FromSeconds(5);
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly IPcMachine _machine;
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;
    private readonly object _gate = new();
    private readonly object _machineGate = new();
    private readonly Dictionary<string, Peer> _peers = [];
    private MachineStatus? _status;
    private TaskCompletionSource _locked = NewSignal();
    private Ring? _ring;
    private Ring? _sounding;
    private PowerCountdown? _countdown;
    private PowerCountdown? _windowsEnding;
    private IReadOnlyList<string> _wake = [];
    private bool _isWatching;
    private bool _isReading;
    private bool _readsAgain;
    private bool _isSleeping;
    private bool _disposed;

    public ManagedPc(IPcPort port, DeviceProfileStore profiles, IPcMachine machine, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _machine = machine;
        _clock = clock;
        _timer = clock.CreateTimer(_ => Refresh(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        port.Connected += Greet;
        port.DevicesChanged += ForgetLost;
        port.Received += Handle;
        profiles.Changed += Update;
    }

    public bool IsOn { get; private set; }

    public Action? ReleaseTarget { get; set; }

    public Action? ReleaseControl { get; set; }

    public string? RingingFor
    {
        get
        {
            lock (_gate) return _ring?.PcName;
        }
    }

    public CountdownInfo? Countdown
    {
        get
        {
            lock (_gate) return _countdown?.Info;
        }
    }

    public event Action? Changed;
    public event Action<string, ManageAction, DateTimeOffset?>? Carried;

    public void SetOn(bool on)
    {
        lock (_gate)
        {
            if (_disposed || IsOn == on) return;
            IsOn = on;
            Update();
        }
        Changed?.Invoke();
    }

    public void SetLocked(bool locked)
    {
        lock (_gate)
        {
            if (locked) _locked.TrySetResult();
            else if (_locked.Task.IsCompleted) _locked = NewSignal();
            PostStates();
        }
    }

    public void StopRinging()
    {
        lock (_gate) EndRing();
        FinishRinging();
    }

    public void CancelCountdown()
    {
        lock (_gate)
        {
            if (_countdown is null) return;
            EndCountdown();
        }
        Tell();
    }

    public void WindowsStays()
    {
        lock (_gate)
        {
            _ = _windowsEnding?.Reply(ManageResult.Failed, ManageReason.Stopped);
            _windowsEnding = null;
        }
    }

    public void Dispose()
    {
        _port.Connected -= Greet;
        _port.DevicesChanged -= ForgetLost;
        _port.Received -= Handle;
        _profiles.Changed -= Update;
        lock (_gate)
        {
            EndCountdown();
            _disposed = true;
            _isWatching = false;
            foreach (var peer in _peers.Values) peer.Outbox.Close();
            _peers.Clear();
        }
        _timer.Dispose();
        StopRinging();
    }

    private bool MayManage(string address) => IsOn && _profiles.For(address) is { Approved: true, ManagesThisPc: true };

    private bool IsCurrent(string address, Peer peer) => _peers.GetValueOrDefault(address) == peer && MayManage(address);

    private bool IsCurrent(PowerCountdown countdown) => IsConnected(countdown) && MayManage(countdown.Address);

    private bool IsConnected(PowerCountdown countdown) =>
        _peers.GetValueOrDefault(countdown.Address) is { } peer && countdown.IsFrom(peer.Outbox);

    private bool IsStillCurrent(string address, Peer peer)
    {
        lock (_gate) return IsCurrent(address, peer);
    }

    private void Greet(string address, int version)
    {
        lock (_gate)
        {
            if (_disposed) return;
            if (_peers.Remove(address, out var old)) old.Outbox.Close();
            if (version >= PcHello.ManageVersion) _peers[address] = new(new(_port, address));
            Update();
        }
    }

    private void ForgetLost()
    {
        lock (_gate)
        {
            var connected = _port.Devices.Select(device => device.Address).ToHashSet();
            var lost = _peers.Keys.Where(address => !connected.Contains(address)).ToList();
            if (lost.Count == 0) return;
            foreach (var address in lost)
                if (_peers.Remove(address, out var peer)) peer.Outbox.Close();
            Update();
        }
    }

    private void Update()
    {
        lock (_gate)
        {
            if (_disposed) return;
            if (_ring is { } ring && !IsCurrent(ring.Address, ring.Peer))
            {
                EndRing();
                _ = Task.Run(FinishRinging);
            }
            if (_countdown is { } countdown && !IsCurrent(countdown))
            {
                EndCountdown();
                _ = Task.Run(Tell);
            }
            var isWatching = _peers.Keys.Any(MayManage);
            if (isWatching != _isWatching)
            {
                _isWatching = isWatching;
                _status = null;
                var interval = isWatching ? ReadInterval : Timeout.InfiniteTimeSpan;
                _timer.Change(interval, interval);
                if (isWatching) ReadAgain();
            }
            PostStates();
        }
    }

    private void ReadAgain()
    {
        lock (_gate)
        {
            _readsAgain = _isReading;
            Refresh();
        }
    }

    private void Refresh()
    {
        lock (_gate)
        {
            if (!_isWatching || _isReading) return;
            _isReading = true;
        }
        _ = Task.Run(ReadStatus);
    }

    private void ReadStatus()
    {
        while (true)
        {
            var status = TryRead();
            lock (_gate)
            {
                if (_isWatching && status is not null) _status = WithLastWake(status);
                PostStates();
                _isReading = _readsAgain && _isWatching;
                _readsAgain = false;
                if (!_isReading) return;
            }
        }
    }

    private MachineStatus WithLastWake(MachineStatus status)
    {
        if (status.Wake.Count > 0) _wake = status.Wake;
        return status with { Wake = _wake };
    }

    private MachineStatus? TryRead()
    {
        try
        {
            lock (_machineGate) return _machine.Read();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void PostStates()
    {
        foreach (var (address, peer) in _peers)
        {
            var state = !MayManage(address) ? ManageState.Denied : _status is { } status ? StateOf(status) : null;
            if (state is null) continue;
            var content = PcJson.Write(state);
            if (peer.LastState is { } last && last.AsSpan().SequenceEqual(content)) continue;
            peer.LastState = content;
            peer.Outbox.PostState(PcMessageType.ManageState, content);
        }
    }

    private ManageState StateOf(MachineStatus status) => new(true, status.Battery, status.Charging, status.Volume, status.Muted, status.CanSleep,
        Locked: _locked.Task.IsCompleted, Ringing: _ring is not null, Countdown: _countdown?.Kind, Wake: status.Wake);

    private void Handle(string address, PcMessage message)
    {
        if (message.Type != PcMessageType.Manage) return;
        var command = message.AsManage;
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) is not { } peer) return;
            if (!MayManage(address)) _ = Reply(peer, command, ManageResult.Refused, ManageReason.NotAllowed);
            else if (command.KnownAction == ManageAction.Cancel && TryCancel(peer, command)) _ = Task.Run(Tell);
            else if (peer.Waiting >= MaxCommands || !peer.TryCount(_clock, MaxCommands, CommandWindow))
                _ = Reply(peer, command, ManageResult.Refused, ManageReason.Busy);
            else if (command.KnownAction == ManageAction.Cancel) _ = Reply(peer, command, ManageResult.Refused, RefusalOfCancel());
            else
            {
                peer.Waiting++;
                if (command.KnownAction is ManageAction.Restart or ManageAction.ShutDown) peer.WaitingCountdowns.Add(command);
                peer.Working = RunAfterAsync(peer.Working, address, peer, command);
            }
        }
    }

    private async Task RunAfterAsync(Task previous, string address, Peer peer, ManageCommand command)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            var refusal = RefusalOf(address, peer, command);
            if (Answer(peer, command, refusal) is not { } answer) return;
            var isSent = await answer.ConfigureAwait(false);
            if (refusal is not null) return;
            if (!isSent)
            {
                Abandon(peer, command);
                return;
            }
            if (FailureOf(address, peer, command) is { } failure)
                await Reply(peer, command, ManageResult.Failed, failure).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate) peer.Waiting--;
        }
    }

    private Task<bool>? Answer(Peer peer, ManageCommand command, ManageReason? refusal)
    {
        lock (_gate)
        {
            if (command.KnownAction is ManageAction.Restart or ManageAction.ShutDown && !peer.WaitingCountdowns.Remove(command)) return null;
            return Reply(peer, command, refusal is null ? ManageResult.Accepted : ManageResult.Refused, refusal);
        }
    }

    private bool TryCancel(Peer peer, ManageCommand command)
    {
        var own = _countdown is { IsEnding: false } countdown && countdown.IsFrom(peer.Outbox) ? countdown : null;
        if (own is null && peer.WaitingCountdowns.Count == 0) return false;
        foreach (var waiting in peer.WaitingCountdowns) _ = Reply(peer, waiting, ManageResult.Accepted);
        var goesAhead = own is null && (IsEndingFor(_countdown, peer) || IsEndingFor(_windowsEnding, peer));
        _ = Reply(peer, command, goesAhead ? ManageResult.Refused : ManageResult.Accepted, goesAhead ? ManageReason.Unavailable : null);
        foreach (var waiting in peer.WaitingCountdowns.Where(waiting => own?.IsFrom(peer.Outbox, waiting.Request) != true))
            _ = Reply(peer, waiting, ManageResult.Cancelled);
        peer.WaitingCountdowns.Clear();
        if (own is not null) EndCountdown();
        return true;
    }

    private static bool IsEndingFor(PowerCountdown? countdown, Peer peer) => countdown is { IsEnding: true } && countdown.IsFrom(peer.Outbox);

    private static Task<bool> Reply(Peer peer, ManageCommand command, ManageResult result, ManageReason? reason = null) =>
        peer.Outbox.Post(PcMessageType.ManageReply, new ManageReply(command.Request, result, reason));

    private ManageReason? RefusalOf(string address, Peer peer, ManageCommand command)
    {
        MachineStatus? status;
        lock (_gate)
        {
            if (!MayManage(address)) return ManageReason.NotAllowed;
            status = _status;
        }
        return command.KnownAction switch
        {
            ManageAction.Volume or ManageAction.Mute or ManageAction.Unmute => HasOutput(status) ? null : ManageReason.Unavailable,
            ManageAction.Ring => !HasOutput(status) ? ManageReason.Unavailable : IsSleeping ? ManageReason.Busy : null,
            ManageAction.Sleep => (status ?? TryRead()) is { CanSleep: true } ? ReserveSleep() : ManageReason.Unavailable,
            ManageAction.Restart => ReserveCountdown(CountdownKind.Restart, address, peer, command),
            ManageAction.ShutDown => ReserveCountdown(CountdownKind.ShutDown, address, peer, command),
            ManageAction.StopRing or ManageAction.Lock => null,
            _ => ManageReason.Unavailable
        };
    }

    private bool IsSleeping
    {
        get
        {
            lock (_gate) return _isSleeping;
        }
    }

    private bool HasOutput(MachineStatus? status) => (status ?? TryRead()) is not { Volume: null };

    private ManageReason? ReserveSleep()
    {
        lock (_gate)
        {
            if (_isSleeping) return ManageReason.Busy;
            _isSleeping = true;
            return null;
        }
    }

    private ManageReason? ReserveCountdown(CountdownKind kind, string address, Peer peer, ManageCommand command)
    {
        lock (_gate)
        {
            if (!IsCurrent(address, peer)) return ManageReason.NotAllowed;
            if (!peer.WaitingCountdowns.Contains(command)) return ManageReason.Unavailable;
            if (_countdown is not null || _isSleeping) return ManageReason.Busy;
            _countdown = new(kind, address, _profiles.For(address)?.Name ?? "", command.Request, peer.Outbox, _clock);
            _port.SetControl(address, true);
            return null;
        }
    }

    private ManageReason RefusalOfCancel() => _countdown is { IsEnding: false } ? ManageReason.NotAllowed : ManageReason.Unavailable;

    private void Abandon(Peer peer, ManageCommand command)
    {
        lock (_gate)
        {
            if (command.KnownAction == ManageAction.Sleep) _isSleeping = false;
            if (_countdown?.IsFrom(peer.Outbox, command.Request) == true) EndCountdown();
        }
    }

    private ManageReason? FailureOf(string address, Peer peer, ManageCommand command)
    {
        try
        {
            return Carry(address, peer, command) ? null : ManageReason.NotAllowed;
        }
        catch (Exception)
        {
            return command.KnownAction != ManageAction.Lock && TryRead() is { Volume: null } ? ManageReason.Unavailable : ManageReason.Error;
        }
    }

    private bool Carry(string address, Peer peer, ManageCommand command)
    {
        switch (command.KnownAction)
        {
            case ManageAction.Volume or ManageAction.Mute or ManageAction.Unmute:
                return ChangeOutput(address, peer, command);
            case ManageAction.Ring:
                return StartRinging(address, peer);
            case ManageAction.Lock:
                return Lock(address, peer, command);
            case ManageAction.StopRing:
                if (!IsStillCurrent(address, peer)) return false;
                StopRinging();
                return true;
            case ManageAction.Restart or ManageAction.ShutDown:
                StartCountdown(address, peer, command);
                return true;
            case ManageAction.Sleep:
                _ = Task.Run(() => SleepAsync(address, peer, command));
                return true;
            default:
                return true;
        }
    }

    private bool ChangeOutput(string address, Peer peer, ManageCommand command)
    {
        lock (_machineGate)
        {
            if (!IsStillCurrent(address, peer)) return false;
            if (command is { KnownAction: ManageAction.Volume, Value: { } volume })
            {
                _sounding?.Sound.KeepVolume();
                _machine.SetVolume(volume);
            }
            else
            {
                _sounding?.Sound.KeepMute();
                _machine.SetMuted(command.KnownAction == ManageAction.Mute);
            }
        }
        return true;
    }

    private bool StartRinging(string address, Peer peer)
    {
        Ring ring;
        lock (_gate)
        {
            if (!IsCurrent(address, peer)) return false;
            if (_ring is not null) return true;
            if (_isSleeping) throw new InvalidOperationException("The PC is going to sleep.");
            _ring = ring = new(address, peer, _profiles.For(address)?.Name ?? "", new(_machine));
            ring.Limit = _clock.CreateTimer(_ => Expire(ring), null, RingLimit, Timeout.InfiniteTimeSpan);
        }
        try
        {
            lock (_machineGate)
            {
                StopEndedSound();
                if (ring.IsEnded) return IsStillCurrent(address, peer);
                ring.Sound.Start();
                _sounding = ring;
            }
        }
        catch (Exception)
        {
            lock (_gate)
                if (_ring == ring) EndRing();
            throw;
        }
        Carried?.Invoke(address, ManageAction.Ring, null);
        TellRinging();
        return true;
    }

    private void Expire(Ring ring)
    {
        lock (_gate)
        {
            if (_ring != ring) return;
            EndRing();
        }
        FinishRinging();
    }

    private void EndRing()
    {
        _ring?.End();
        _ring = null;
    }

    private void FinishRinging()
    {
        bool isStopped;
        lock (_machineGate) isStopped = StopEndedSound();
        if (isStopped) TellRinging();
    }

    private bool StopEndedSound()
    {
        if (_sounding is not { IsEnded: true } ended) return false;
        _sounding = null;
        try
        {
            ended.Sound.Stop();
        }
        catch (Exception)
        {
            return true;
        }
        return true;
    }

    private void TellRinging()
    {
        ReadAgain();
        Tell();
    }

    private void Tell()
    {
        lock (_gate)
            if (_disposed) return;
        try
        {
            Changed?.Invoke();
        }
        catch (Exception)
        {
            return;
        }
    }

    private void StartCountdown(string address, Peer peer, ManageCommand command)
    {
        PowerCountdown countdown;
        lock (_gate)
        {
            if (_countdown is not { } reserved || !reserved.IsFrom(peer.Outbox, command.Request)) return;
            countdown = reserved;
            countdown.Start(() => Tick(countdown));
            PostStates();
        }
        Carried?.Invoke(address, countdown.Kind == CountdownKind.Restart ? ManageAction.Restart : ManageAction.ShutDown, null);
        Tell();
        _ = Task.Run(() => ReleaseTargetFor(countdown));
    }

    private void ReleaseTargetFor(PowerCountdown countdown)
    {
        try
        {
            ReleaseTarget?.Invoke();
        }
        catch (Exception)
        {
            Fail(countdown, ManageReason.Error);
        }
    }

    private void Tick(PowerCountdown countdown)
    {
        Task<bool>? ending = null;
        lock (_gate)
        {
            if (_countdown != countdown) return;
            if (countdown.HasGap) EndCountdown();
            else if (countdown.IsOver)
            {
                _port.SetControl(countdown.Address, false);
                ending = countdown.SendEnding();
            }
            else countdown.WaitForNextSecond();
        }
        Tell();
        if (ending is not null) _ = Task.Run(() => EndWindowsAsync(countdown, ending));
    }

    private async Task EndWindowsAsync(PowerCountdown countdown, Task<bool> ending)
    {
        try
        {
            if (await ending.WaitAsync(EndingLimit, _clock).ConfigureAwait(false))
            {
                StopRinging();
                ReleaseControl?.Invoke();
                if (TryEndWindows(countdown)) Tell();
            }
            Fail(countdown, ManageReason.Stopped);
        }
        catch (Exception)
        {
            Fail(countdown, ManageReason.Error);
        }
    }

    private bool TryEndWindows(PowerCountdown countdown)
    {
        lock (_machineGate)
        {
            lock (_gate)
            {
                if (_countdown != countdown || !IsCurrent(countdown) || countdown.HasGap) return false;
                _countdown = null;
                _windowsEnding = countdown;
            }
            try
            {
                _machine.EndWindows(countdown.Kind);
            }
            catch (Exception)
            {
                lock (_gate)
                {
                    if (_windowsEnding == countdown) _ = countdown.Reply(ManageResult.Failed, ManageReason.Error);
                    _windowsEnding = null;
                }
            }
            lock (_gate) PostStates();
            return true;
        }
    }

    private void Fail(PowerCountdown countdown, ManageReason reason)
    {
        lock (_gate)
        {
            if (_countdown != countdown) return;
            EndCountdown(reason);
        }
        Tell();
    }

    private void EndCountdown(ManageReason? failure = null)
    {
        if (_countdown is not { } countdown) return;
        _countdown = null;
        countdown.Stop();
        if (!countdown.IsEnding && IsConnected(countdown)) _port.SetControl(countdown.Address, false);
        if (countdown.IsEnding) failure ??= ManageReason.Stopped;
        _ = countdown.Reply(failure is null ? ManageResult.Cancelled : ManageResult.Failed, failure);
        PostStates();
    }

    private bool Lock(string address, Peer peer, ManageCommand command)
    {
        Task locked;
        lock (_gate)
        {
            if (!IsCurrent(address, peer)) return false;
            locked = _locked.Task;
        }
        if (locked.IsCompleted) return true;
        ReleaseControl?.Invoke();
        if (!IsStillCurrent(address, peer)) return false;
        _machine.Lock();
        _ = ConfirmLockAsync(locked, address, peer, command);
        return true;
    }

    private async Task ConfirmLockAsync(Task locked, string address, Peer peer, ManageCommand command)
    {
        try
        {
            await locked.WaitAsync(LockLimit, _clock).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            if (!locked.IsCompleted)
            {
                await Reply(peer, command, ManageResult.Failed, ManageReason.Error).ConfigureAwait(false);
                return;
            }
        }
        Carried?.Invoke(address, ManageAction.Lock, null);
    }

    private async Task SleepAsync(string address, Peer peer, ManageCommand command)
    {
        ManageReason? failure = null;
        try
        {
            if (IsStillCurrent(address, peer))
            {
                StopRinging();
                CancelCountdown();
                ReleaseControl?.Invoke();
            }
            if (IsStillCurrent(address, peer))
            {
                var startedAt = _clock.GetUtcNow();
                _machine.Sleep();
                Carried?.Invoke(address, ManageAction.Sleep, startedAt);
            }
            else failure = ManageReason.NotAllowed;
        }
        catch (Exception)
        {
            failure = ManageReason.Error;
        }
        finally
        {
            lock (_gate) _isSleeping = false;
        }
        if (failure is not null) await Reply(peer, command, ManageResult.Failed, failure).ConfigureAwait(false);
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Ring(string address, Peer peer, string pcName, Ringing sound)
    {
        private volatile bool _isEnded;

        public string Address => address;
        public Peer Peer => peer;
        public string PcName => pcName;
        public Ringing Sound => sound;
        public ITimer? Limit { get; set; }
        public bool IsEnded => _isEnded;

        public void End()
        {
            _isEnded = true;
            Limit?.Dispose();
        }
    }

    private sealed class Peer(PcOutbox outbox)
    {
        private readonly Queue<long> _commands = new();

        public PcOutbox Outbox => outbox;
        public byte[]? LastState { get; set; }
        public Task Working { get; set; } = Task.CompletedTask;
        public int Waiting { get; set; }
        public List<ManageCommand> WaitingCountdowns { get; } = [];

        public bool TryCount(TimeProvider clock, int limit, TimeSpan window)
        {
            var now = clock.GetTimestamp();
            while (_commands.TryPeek(out var oldest) && clock.GetElapsedTime(oldest, now) >= window) _commands.Dequeue();
            if (_commands.Count >= limit) return false;
            _commands.Enqueue(now);
            return true;
        }
    }
}
