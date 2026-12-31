namespace LazyControl.Core;

public sealed class NoticesOut : IDisposable
{
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly ISystemNotices _system;
    private readonly NoticeRules _rules;
    private readonly PictureExchange _pictures;
    private readonly TimeProvider _clock;
    private readonly PcPeers _peers;
    private readonly object _gate = new();
    private readonly Dictionary<string, NoticeSender> _senders = [];
    private readonly Dictionary<string, PcOutbox> _open = [];
    private readonly Dictionary<string, int> _numbers = [];
    private int _lastNumber;
    private volatile bool _isOn;

    public NoticesOut(IPcPort port, DeviceProfileStore profiles, ISystemNotices system, NoticeRules rules, PictureExchange pictures, SeenApps apps, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _system = system;
        _rules = rules;
        _pictures = pictures;
        Apps = apps;
        _clock = clock;
        _peers = new(port, profiles);
        _peers.Began += Begin;
        _peers.Ended += End;
        port.Received += Receive;
        profiles.Changed += Refresh;
        system.Changed += Refresh;
        rules.Changed += Refresh;
    }

    public SeenApps Apps { get; }
    public NoticeAccess Access => _system.Access;

    public void SetOn(bool on)
    {
        _isOn = on;
        Refresh();
    }

    public void RememberFromViewer(string address, DeviceNotice notice)
    {
        lock (_gate) _senders.GetValueOrDefault(address)?.RememberFromViewer(notice);
    }

    public bool HasNamed(string address, string picture)
    {
        lock (_gate) return MayGet(address) && _senders.GetValueOrDefault(address)?.HasNamed(picture) is true;
    }

    public void Dispose()
    {
        _port.Received -= Receive;
        _profiles.Changed -= Refresh;
        _system.Changed -= Refresh;
        _rules.Changed -= Refresh;
        _peers.Dispose();
        _system.SetOn(false);
        lock (_gate)
            foreach (var sender in _senders.Values) sender.Dispose();
    }

    private void Begin(string address, PcOutbox outbox)
    {
        lock (_gate)
        {
            if (!_senders.TryGetValue(address, out var sender)) _senders[address] = sender = new(_clock);
            _open[address] = outbox;
            sender.Begin(outbox.Post);
        }
        Refresh();
    }

    private void End(string address)
    {
        lock (_gate)
        {
            _open.Remove(address);
            _senders.GetValueOrDefault(address)?.End();
        }
        Refresh();
    }

    private void Receive(string address, PcMessage message)
    {
        if (message.Type == PcMessageType.NoticesOn) SetWanted(address, message.AsFlag);
        else if (message.Type == PcMessageType.NoticeAct) Act(address, message.AsNoticeAct);
    }

    private void SetWanted(string address, bool isWanted)
    {
        NoticeSender? sender;
        lock (_gate) sender = _open.ContainsKey(address) ? _senders.GetValueOrDefault(address) : null;
        sender?.SetWanted(isWanted);
    }

    private void Act(string address, NoticeAct act)
    {
        lock (_gate)
        {
            if (!_open.TryGetValue(address, out var outbox) || !_senders.TryGetValue(address, out var sender)) return;
            var mayReply = _profiles.For(address) is { RepliesToNotices: true };
            var refusal = MayGet(address) ? sender.Refuses(act, mayReply) : NoticeResult.NotAllowed;
            var result = refusal ?? (act.Action == NoticeAction.Dismiss && Dismiss(act.Id) ? NoticeResult.Done : NoticeResult.NotPossible);
            _ = outbox.Post(PcMessageType.NoticeDone, new NoticeDone(act.Request, result).ToBytes());
        }
    }

    private bool Dismiss(int id) => _numbers.FirstOrDefault(number => number.Value == id).Key is { } key && _system.Dismiss(key);

    private bool MayGet(string address) => _isOn && _profiles.For(address) is { IsPc: true, Approved: true, ReceivesNotices: true };

    private void Refresh()
    {
        lock (_gate)
        {
            var isNeeded = _open.Keys.Any(MayGet);
            _system.SetOn(isNeeded);
            var present = isNeeded && _system.Access == NoticeAccess.Allowed && _system.Present is { } notices ? Prepare(notices) : null;
            foreach (var address in _open.Keys) _senders[address].Update(MayGet(address) ? present : null);
        }
        Apps.TellNew();
    }

    private List<DeviceNotice> Prepare(IReadOnlyList<SystemNotice> notices)
    {
        foreach (var gone in _numbers.Keys.Except(notices.Select(notice => notice.Key)).ToList()) _numbers.Remove(gone);
        List<DeviceNotice> prepared = [];
        foreach (var notice in notices)
        {
            var app = DeviceNotice.NameOf(notice.App);
            var appId = NoticeText.Prepare(notice.AppId, DeviceNotice.MaxAppId) ?? app;
            if (OwnApp.Is(appId, app)) continue;
            Apps.Add(appId, app);
            if (_rules.Hides(appId, app)) continue;
            if (!_numbers.TryGetValue(notice.Key, out var number)) _numbers[notice.Key] = number = ++_lastNumber;
            var hasCode = OneTimeCode.IsIn(notice.Title, notice.Text);
            prepared.Add(new(number, app, appId, hasCode ? null : NoticeText.Prepare(notice.Title, DeviceNotice.MaxTitle),
                hasCode ? null : NoticeText.Prepare(notice.Text, DeviceNotice.MaxText, keepsLines: true),
                Math.Clamp(notice.Time.ToUnixTimeMilliseconds(), 0, DeviceNotice.MaxTime), Quiet: false, Reply: false, _pictures.Offer(notice.Icon)));
        }
        return [.. prepared.OrderBy(notice => notice.Id)];
    }
}
