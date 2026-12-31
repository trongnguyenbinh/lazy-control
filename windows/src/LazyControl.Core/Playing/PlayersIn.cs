namespace LazyControl.Core;

public sealed record DevicePlayer(string Address, bool IsCurrent, bool IsStopped, Playing State, int? Position);

public sealed class PlayersIn : IDisposable
{
    private const int MaxMessages = 150;
    private static readonly TimeSpan MessageSpan = TimeSpan.FromSeconds(10);
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly PictureExchange _pictures;
    private readonly TimeProvider _clock;
    private readonly PcPeers _peers;
    private readonly object _gate = new();
    private readonly Dictionary<string, Viewed> _devices = [];
    private volatile bool _isOn;

    public PlayersIn(IPcPort port, DeviceProfileStore profiles, PictureExchange pictures, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _pictures = pictures;
        _clock = clock;
        _peers = new(port, profiles);
        _peers.Began += Begin;
        _peers.Ended += End;
        port.Received += Receive;
        profiles.Changed += Tell;
    }

    public event Action? Changed;
    public event Action<StatusMessage>? Notice;

    public IReadOnlyList<DevicePlayer> Devices
    {
        get
        {
            lock (_gate)
                return [.. _devices.Where(device => device.Value.IsStopped || device.Value.Player.State.HasPlayer).Select(device =>
                    new DevicePlayer(device.Key, device.Value.Player.IsCurrent, device.Value.IsStopped, device.Value.Player.State, device.Value.Player.Position))];
        }
    }

    public void SetOn(bool on)
    {
        _isOn = on;
        Tell();
    }

    public bool Takes(string address)
    {
        lock (_gate) return _isOn && _devices.GetValueOrDefault(address)?.IsStopped is not true && _profiles.For(address) is { IsPc: true, Approved: true };
    }

    public void AskAgain(string address)
    {
        lock (_gate)
            if (_devices.GetValueOrDefault(address) is { } device) device.Resume();
        Tell();
        Changed?.Invoke();
    }

    public void Act(string address, PlayerAction action, int? track, int? position)
    {
        lock (_gate)
            if (_devices.GetValueOrDefault(address) is { Outbox: { } outbox } device && device.Player.Act(action, track, position) is { } act)
                _ = outbox.Post(PcMessageType.PlayingAct, act.ToBytes());
    }

    public void Dispose()
    {
        _port.Received -= Receive;
        _profiles.Changed -= Tell;
        _peers.Dispose();
    }

    private void Begin(string address, PcOutbox outbox)
    {
        lock (_gate)
        {
            if (!_devices.TryGetValue(address, out var device)) _devices[address] = device = new(new(_clock), new(MaxMessages, MessageSpan, _clock));
            device.Outbox = outbox;
            device.Told = null;
        }
        Tell();
    }

    private void End(string address)
    {
        lock (_gate)
        {
            if (!_devices.TryGetValue(address, out var device)) return;
            device.Outbox = null;
            device.Player.End();
        }
        Changed?.Invoke();
    }

    private void Tell()
    {
        var hasCleared = false;
        lock (_gate)
            foreach (var (address, device) in _devices)
            {
                var takes = Takes(address);
                if (!_isOn || _profiles.For(address) is not { Approved: true }) device.Resume();
                if (!takes && device.Player.State.HasPlayer)
                {
                    device.Player.Take(Playing.Nothing);
                    hasCleared = true;
                }
                if (device.Outbox is null || device.Told == takes) continue;
                device.Told = takes;
                device.Outbox.PostState(PcMessageType.PlayingOn, PcMessage.Flag(takes));
            }
        if (hasCleared) Changed?.Invoke();
    }

    private void Receive(string address, PcMessage message)
    {
        if (message.Type != PcMessageType.Playing || !Takes(address)) return;
        var state = message.AsPlaying;
        var isTooMuch = false;
        lock (_gate)
        {
            if (_devices.GetValueOrDefault(address) is not { Outbox: not null } device) return;
            isTooMuch = !device.Messages.TryCount();
            if (!Takes(address)) return;
            device.IsStopped = isTooMuch;
            if (!isTooMuch) device.Player.Take(state);
        }
        if (isTooMuch)
        {
            Tell();
            Notice?.Invoke(new(MessageId.PlayerTooMany, _profiles.For(address)?.Name ?? ""));
        }
        else _pictures.Want(address, state.Cover);
        Changed?.Invoke();
    }

    private sealed class Viewed(RemotePlayer player, RateLimit messages)
    {
        public RemotePlayer Player => player;
        public RateLimit Messages => messages;
        public PcOutbox? Outbox { get; set; }
        public bool? Told { get; set; }
        public bool IsStopped { get; set; }

        public void Resume()
        {
            if (!IsStopped) return;
            IsStopped = false;
            messages.Clear();
        }
    }
}
