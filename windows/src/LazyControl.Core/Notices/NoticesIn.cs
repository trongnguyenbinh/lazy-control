namespace LazyControl.Core;

public sealed record DeviceNotices(string Address, bool IsCurrent, IReadOnlyList<NoticeEntry> Entries);

public sealed class NoticesIn : IDisposable
{
    private const int MaxMessages = 300;
    private const int MaxAnnounced = 10;
    private static readonly TimeSpan MessageSpan = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan AnnounceSpan = TimeSpan.FromSeconds(60);
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly PictureExchange _pictures;
    private readonly NoticeRules _rules;
    private readonly TimeProvider _clock;
    private readonly PcPeers _peers;
    private readonly object _gate = new();
    private readonly Dictionary<string, Viewed> _devices = [];
    private volatile bool _isOn;

    public NoticesIn(IPcPort port, DeviceProfileStore profiles, NoticeRules rules, PictureExchange pictures, SeenApps apps, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _rules = rules;
        _pictures = pictures;
        Apps = apps;
        _clock = clock;
        _peers = new(port, profiles);
        _peers.Began += Begin;
        _peers.Ended += End;
        port.Received += Receive;
        profiles.Changed += Tell;
    }

    public SeenApps Apps { get; }

    public event Action? Changed;
    public event Action<StatusMessage>? Notice;
    public event Action<string, DeviceNotice>? Arrived;
    public event Action<string, DeviceNotice>? Announced;
    public event Action<string, int, NoticeState>? Replied;

    public IReadOnlyList<DeviceNotices> Devices
    {
        get
        {
            lock (_gate)
                return [.. _devices.Where(device => Takes(device.Key)).Select(device => new DeviceNotices(device.Key, device.Value.List.IsCurrent,
                    [.. device.Value.List.Entries.Where(entry => _rules.RuleFor(entry.Notice.AppId) != ShowRule.Hide)])).Where(device => device.Entries.Count > 0)];
        }
    }

    public void SetOn(bool on)
    {
        _isOn = on;
        Tell();
    }

    public bool Takes(string address) => _isOn && _profiles.For(address) is { IsPc: true, Approved: true, SendsNotices: true };

    public DeviceNotice? Find(string address, int id)
    {
        lock (_gate)
            return Takes(address) && _devices.GetValueOrDefault(address)?.List.Entries.FirstOrDefault(entry => entry.Notice.Id == id)?.Notice is { } notice
                && _rules.RuleFor(notice.AppId) != ShowRule.Hide ? notice : null;
    }

    public void Dismiss(string address, int id) => Act(address, id, NoticeAction.Dismiss, null);

    public bool Reply(string address, int id, string typed) =>
        NoticeAct.PrepareReply(typed) is { } text && Act(address, id, NoticeAction.Reply, text);

    public void Clear()
    {
        lock (_gate)
            foreach (var device in _devices.Values) device.List.Clear();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _port.Received -= Receive;
        _profiles.Changed -= Tell;
        _peers.Dispose();
        lock (_gate)
            foreach (var device in _devices.Values) device.Timer.Dispose();
    }

    private void Begin(string address, PcOutbox outbox)
    {
        lock (_gate)
        {
            if (!_devices.TryGetValue(address, out var device)) _devices[address] = device = Create(address);
            device.Outbox = outbox;
            device.Told = null;
            device.List.Begin();
        }
        Tell();
    }

    private Viewed Create(string address) => new(new(_clock), new(MaxMessages, MessageSpan, _clock), new(MaxAnnounced, AnnounceSpan, _clock),
        _clock.CreateTimer(_ => Expire(address), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));

    private void End(string address)
    {
        IReadOnlyList<NoticeOutcome> outcomes = [];
        lock (_gate)
        {
            if (!_devices.TryGetValue(address, out var device)) return;
            device.Outbox = null;
            outcomes = device.List.End();
        }
        Raise(address, outcomes);
        Changed?.Invoke();
    }

    private void Tell()
    {
        var hasCleared = false;
        lock (_gate)
            foreach (var (address, device) in _devices)
            {
                var takes = Takes(address);
                if (!takes)
                {
                    hasCleared |= device.List.Entries.Count > 0;
                    device.List.Clear();
                }
                else if (!device.WasTaken) device.Messages.Clear();
                device.WasTaken = takes;
                if (device.Outbox is null || device.Told == takes) continue;
                device.Told = takes;
                device.Outbox.PostState(PcMessageType.NoticesOn, PcMessage.Flag(takes));
            }
        if (hasCleared) Changed?.Invoke();
    }

    private void Receive(string address, PcMessage message)
    {
        if (message.Type is not (PcMessageType.Notice or PcMessageType.NoticeGone or PcMessageType.NoticeDone) || !Takes(address)) return;
        if (message.Type == PcMessageType.NoticeDone) Settle(address, message.AsNoticeDone);
        else if (!HasRoom(address)) TurnOff(address);
        else if (message.Type == PcMessageType.Notice) Put(address, message.AsNotice);
        else Remove(address, message.AsNoticeGone);
    }

    private bool HasRoom(string address)
    {
        lock (_gate) return _devices.GetValueOrDefault(address)?.Messages.TryCount() is not false;
    }

    private void TurnOff(string address)
    {
        var name = _profiles.For(address)?.Name ?? "";
        try
        {
            _profiles.Update(address, saved => saved?.WithSendsNotices(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notice?.Invoke(new(MessageId.SettingsFailed, error.Message));
        }
        Notice?.Invoke(new(MessageId.NoticesTooMany, name));
    }

    private void Put(string address, DeviceNotice notice)
    {
        var rule = _rules.RuleFor(notice.AppId);
        bool isAnnounced;
        lock (_gate)
        {
            if (_devices.GetValueOrDefault(address) is not { Outbox: not null } device || !Takes(address)) return;
            device.List.Put(notice);
            isAnnounced = !notice.Quiet && rule == ShowRule.Show && device.Announced.TryCount();
        }
        Apps.Add(notice.AppId, notice.App);
        _pictures.Want(address, notice.Icon);
        Arrived?.Invoke(address, notice);
        Changed?.Invoke();
        if (isAnnounced) Announced?.Invoke(address, notice);
    }

    private void Remove(string address, int id)
    {
        lock (_gate) _devices.GetValueOrDefault(address)?.List.Remove(id);
        Changed?.Invoke();
    }

    private bool Act(string address, int id, NoticeAction action, string? text)
    {
        lock (_gate)
        {
            if (_devices.GetValueOrDefault(address) is not { Outbox: { } outbox } device || device.List.Act(id, action, text) is not { } act) return false;
            _ = outbox.Post(PcMessageType.NoticeAct, act.ToBytes());
            device.SetTimer();
        }
        Changed?.Invoke();
        return true;
    }

    private void Settle(string address, NoticeDone done)
    {
        NoticeOutcome? outcome;
        lock (_gate) outcome = _devices.GetValueOrDefault(address)?.List.Settle(done);
        if (outcome is null) return;
        Raise(address, [outcome]);
        Changed?.Invoke();
    }

    private void Expire(string address)
    {
        IReadOnlyList<NoticeOutcome> outcomes;
        lock (_gate)
        {
            if (!_devices.TryGetValue(address, out var device)) return;
            outcomes = device.List.Expire();
            device.SetTimer();
        }
        if (outcomes.Count == 0) return;
        Raise(address, outcomes);
        Changed?.Invoke();
    }

    private void Raise(string address, IReadOnlyList<NoticeOutcome> outcomes)
    {
        foreach (var outcome in outcomes.Where(outcome => outcome.Action == NoticeAction.Reply)) Replied?.Invoke(address, outcome.Id, outcome.State);
    }

    private sealed class Viewed(NoticeList list, RateLimit messages, RateLimit announced, ITimer timer)
    {
        public NoticeList List => list;
        public RateLimit Messages => messages;
        public RateLimit Announced => announced;
        public ITimer Timer => timer;
        public PcOutbox? Outbox { get; set; }
        public bool? Told { get; set; }
        public bool WasTaken { get; set; }

        public void SetTimer() => timer.Change(list.Wait ?? Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }
}
