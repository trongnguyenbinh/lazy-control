namespace LazyControl.Core;

public sealed record ManagedView(ManageState? State, CountdownKind? OwnCountdown, bool IsWaking, bool CanWake);

public sealed class PcManager : IDisposable
{
    private static readonly TimeSpan ReplyLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LockOrSleepLimit = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan WakeLimit = TimeSpan.FromSeconds(90);
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly WakeSender _wake;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, Peer> _peers = [];
    private readonly Dictionary<string, Waking> _wakings = [];
    private bool _disposed;

    public PcManager(IPcPort port, DeviceProfileStore profiles, WakeSender wake, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _wake = wake;
        _clock = clock;
        port.Connected += Greet;
        port.DevicesChanged += ForgetLost;
        port.Received += Handle;
        profiles.Changed += ForgetRemoved;
    }

    public bool IsOn { get; private set; }

    public event Action? Changed;
    public event Action<StatusMessage>? Notice;
    public event Action<string, ManageAction>? Sent;

    public void SetOn(bool on)
    {
        List<string> connected;
        lock (_gate)
        {
            if (_disposed || IsOn == on) return;
            IsOn = on;
            foreach (var peer in _peers.Values)
            {
                if (!on && peer.Own is not null) _ = peer.Outbox.Post(PcMessageType.Manage, peer.Next(ManageAction.Cancel));
                peer.Forget();
            }
            if (!on) StopWaking(_wakings.Keys);
            connected = [.. _peers.Keys];
        }
        foreach (var address in connected) LearnWakeAddresses(address);
        Changed?.Invoke();
    }

    public ManagedView? For(string address)
    {
        lock (_gate)
        {
            if (!IsOn || _profiles.For(address) is not { IsPc: true, Approved: true } profile) return null;
            var peer = _peers.GetValueOrDefault(address);
            return new(profile.IsPhone ? peer?.State?.OfPhone() : peer?.State, peer?.Own?.Kind, _wakings.ContainsKey(address), profile.CanWake && !IsConnected(address));
        }
    }

    public void Send(string address, ManageAction action, int? value = null)
    {
        if (!Enum.IsDefined(action)) return;
        lock (_gate)
        {
            if (!IsOn || _peers.GetValueOrDefault(address) is not { } peer) return;
            if (IsPhone(address) && !(action is ManageAction.Ring or ManageAction.StopRing && peer.State is { Allowed: true })) return;
            if (action == ManageAction.Volume && (value is null || !ManageState.IsPercent(value))) return;
            CountdownKind? kind = action switch
            {
                ManageAction.Restart => CountdownKind.Restart,
                ManageAction.ShutDown => CountdownKind.ShutDown,
                _ => null
            };
            if (kind is not null && peer.Own is not null) return;
            var command = peer.Next(action, value);
            if (kind is { } started)
            {
                peer.Own = new(command.Request, started);
                _port.SetControl(address, true);
            }
            peer.Open[command.Request] = new(_clock.CreateTimer(_ => Expire(address, peer, command.Request), null, ReplyLimit, Timeout.InfiniteTimeSpan),
                action is ManageAction.Lock or ManageAction.Sleep ? LockOrSleepLimit : ReplyLimit);
            _ = peer.Outbox.Post(PcMessageType.Manage, command);
        }
        Sent?.Invoke(address, action);
        Changed?.Invoke();
    }

    public void Wake(string address)
    {
        lock (_gate)
        {
            if (!IsOn || _wakings.ContainsKey(address) || IsConnected(address) || _profiles.For(address) is not { CanWake: true } profile) return;
            var waking = new Waking();
            _wakings[address] = waking;
            waking.Start(_clock.CreateTimer(_ => GiveUp(address, waking), null, WakeLimit, Timeout.InfiniteTimeSpan),
                stop => _wake.SendAsync(profile.WakeAddresses, stop));
        }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _port.Connected -= Greet;
        _port.DevicesChanged -= ForgetLost;
        _port.Received -= Handle;
        _profiles.Changed -= ForgetRemoved;
        lock (_gate)
        {
            _disposed = true;
            IsOn = false;
            foreach (var (address, peer) in _peers)
            {
                if (peer.Own is not null) _port.SetControl(address, false);
                peer.Outbox.Close();
                peer.Forget();
            }
            _peers.Clear();
            StopWaking(_wakings.Keys);
        }
    }

    private void Greet(string address, int version)
    {
        lock (_gate)
        {
            if (_disposed) return;
            StopWaking([address]);
            if (_peers.Remove(address, out var old)) old.Outbox.Close();
            if (version >= PcHello.ManageVersion) _peers[address] = new(new(_port, address));
        }
        Changed?.Invoke();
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
        }
        Changed?.Invoke();
    }

    private void ForgetRemoved()
    {
        lock (_gate)
        {
            var removed = _wakings.Keys.Where(address => _profiles.For(address) is not { CanWake: true }).ToList();
            if (removed.Count == 0) return;
            StopWaking(removed);
        }
        Changed?.Invoke();
    }

    private void StopWaking(IEnumerable<string> addresses)
    {
        foreach (var address in addresses.ToList())
            if (_wakings.Remove(address, out var waking)) waking.Stop();
    }

    private void GiveUp(string address, Waking waking)
    {
        lock (_gate)
        {
            if (_wakings.GetValueOrDefault(address) != waking) return;
            StopWaking([address]);
        }
        Report(address, MessageId.WakeFailed);
        Changed?.Invoke();
    }

    private bool IsPhone(string address) => _profiles.For(address) is { IsPhone: true };

    private bool IsConnected(string address) => _port.Devices.Any(device => device.Address == address);

    private void LearnWakeAddresses(string address)
    {
        try
        {
            _profiles.Update(address, saved => ShownState(address) is { } state ? saved?.LearnWakeAddresses(state) : null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notice?.Invoke(new(MessageId.SettingsFailed, error.Message));
        }
    }

    private ManageState? ShownState(string address)
    {
        lock (_gate) return IsOn ? _peers.GetValueOrDefault(address)?.State : null;
    }

    private void Handle(string address, PcMessage message)
    {
        switch (message.Type)
        {
            case PcMessageType.ManageState:
                StateArrived(address, message.AsManageState);
                break;
            case PcMessageType.ManageReply:
                Replied(address, message.AsManageReply);
                break;
        }
    }

    private void StateArrived(string address, ManageState state)
    {
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) is not { } peer) return;
            peer.State = state;
            if (!IsOn) return;
        }
        LearnWakeAddresses(address);
        Changed?.Invoke();
    }

    private void Replied(string address, ManageReply reply)
    {
        bool isShown;
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) is not { } peer) return;
            var isExpected = EndsOwnCountdown(address, peer, reply);
            if (peer.Open.TryGetValue(reply.Request, out var open))
            {
                isExpected = true;
                if (reply.Result == ManageResult.Accepted) open.Accept();
                else if (peer.Open.Remove(reply.Request)) open.Dispose();
            }
            isShown = IsOn && isExpected;
        }
        if (!isShown) return;
        if (reply.HasNoEffect) Report(address, MessageOf(reply, IsPhone(address)));
        Changed?.Invoke();
    }

    private bool EndsOwnCountdown(string address, Peer peer, ManageReply reply)
    {
        if (peer.Own?.Request == reply.Request && reply.Result != ManageResult.Accepted)
        {
            peer.Own = null;
            peer.Ending = reply.Result == ManageResult.Ending ? reply.Request : null;
            _port.SetControl(address, false);
            return true;
        }
        if (peer.Ending != reply.Request || reply.Result != ManageResult.Failed) return false;
        peer.Ending = null;
        return true;
    }

    private void Expire(string address, Peer peer, int request)
    {
        lock (_gate)
        {
            if (!peer.Open.Remove(request, out var open)) return;
            open.Dispose();
            if (!IsOn || open.IsAccepted) return;
        }
        Report(address, MessageId.ManageNotConfirmed);
    }

    private void Report(string address, MessageId message) => Notice?.Invoke(new(message, _profiles.For(address)?.Name ?? ""));

    private static MessageId MessageOf(ManageReply reply, bool isPhone) => reply.Reason switch
    {
        ManageReason.NotAllowed => MessageId.ManageNotAllowed,
        ManageReason.Busy => MessageId.ManageBusy,
        ManageReason.Unavailable => isPhone ? MessageId.PhoneCannotRing : MessageId.ManageUnavailable,
        ManageReason.Locked => MessageId.ManageLocked,
        ManageReason.Stopped => MessageId.ManageStopped,
        _ => MessageId.ManageFailed
    };

    private sealed record OwnCountdown(int Request, CountdownKind Kind);

    private sealed class Waking
    {
        private readonly CancellationTokenSource _stop = new();
        private ITimer? _timer;

        public void Start(ITimer timer, Func<CancellationToken, Task> send)
        {
            _timer = timer;
            _ = Task.Run(() => send(_stop.Token));
        }

        public void Stop()
        {
            _timer?.Dispose();
            _ = _stop.CancelAsync();
        }
    }

    private sealed class Peer(PcOutbox outbox)
    {
        private int _lastRequest;

        public PcOutbox Outbox => outbox;
        public ManageState? State { get; set; }
        public OwnCountdown? Own { get; set; }
        public int? Ending { get; set; }
        public Dictionary<int, OpenCommand> Open { get; } = [];

        public ManageCommand Next(ManageAction action, int? value = null) => ManageCommand.Of(++_lastRequest, action, value);

        public void Forget()
        {
            foreach (var open in Open.Values) open.Dispose();
            Open.Clear();
        }
    }

    private sealed class OpenCommand(ITimer timer, TimeSpan resultLimit) : IDisposable
    {
        public bool IsAccepted { get; private set; }

        public void Accept()
        {
            IsAccepted = true;
            timer.Change(resultLimit, Timeout.InfiniteTimeSpan);
        }

        public void Dispose() => timer.Dispose();
    }
}
