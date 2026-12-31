namespace LazyControl.Core;

public sealed class PlayersOut : IDisposable
{
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly ISystemPlayers _system;
    private readonly NoticeRules _rules;
    private readonly PictureExchange _pictures;
    private readonly SeenApps _apps;
    private readonly TimeProvider _clock;
    private readonly PcPeers _peers;
    private readonly object _gate = new();
    private readonly Dictionary<string, PlayerSender> _open = [];
    private readonly HashSet<string> _wanting = [];
    private (string App, string? Title, string? Artist) _title;
    private int _track;
    private string? _appId;

    public PlayersOut(IPcPort port, DeviceProfileStore profiles, ISystemPlayers system, NoticeRules rules, PictureExchange pictures, SeenApps apps, TimeProvider clock)
    {
        _port = port;
        _profiles = profiles;
        _system = system;
        _rules = rules;
        _pictures = pictures;
        _apps = apps;
        _clock = clock;
        _peers = new(port, profiles);
        _peers.Began += Begin;
        _peers.Ended += End;
        port.Received += Receive;
        profiles.Changed += Refresh;
        system.Changed += Refresh;
        rules.Changed += Refresh;
    }

    public bool HasNamed(string address, string picture)
    {
        lock (_gate) return MaySee(address) && _open.GetValueOrDefault(address)?.HasNamed(picture) is true;
    }

    public void Dispose()
    {
        _port.Received -= Receive;
        _profiles.Changed -= Refresh;
        _system.Changed -= Refresh;
        _rules.Changed -= Refresh;
        _peers.Dispose();
        _system.SetOn(false);
    }

    private void Begin(string address, PcOutbox outbox)
    {
        var sender = new PlayerSender(_clock);
        sender.Begin(outbox.Post);
        lock (_gate) _open[address] = sender;
        Refresh();
    }

    private void End(string address)
    {
        lock (_gate)
        {
            _wanting.Remove(address);
            if (_open.Remove(address, out var sender)) sender.Dispose();
        }
        Refresh();
    }

    private void Receive(string address, PcMessage message)
    {
        if (message.Type is not (PcMessageType.PlayingOn or PcMessageType.PlayingAct)) return;
        PlayerSender? sender;
        lock (_gate) sender = _open.GetValueOrDefault(address);
        if (sender is null) return;
        if (message.Type == PcMessageType.PlayingAct)
        {
            Act(address, sender, message.AsPlayingAct);
            return;
        }
        var isWanted = message.AsFlag;
        lock (_gate)
        {
            if (isWanted) _wanting.Add(address);
            else _wanting.Remove(address);
        }
        Refresh();
        sender.SetWanted(isWanted);
    }

    private void Act(string address, PlayerSender sender, PlayingAct asked)
    {
        PlayingAct? act;
        string? appId;
        lock (_gate) (act, appId) = (MaySee(address) ? sender.Check(asked) : null, _appId);
        if (act?.Action is { } action && appId is not null)
            _system.Act(appId, action, act.Position is { } position ? TimeSpan.FromMilliseconds(position) : null);
    }

    private bool MaySee(string address) => _profiles.For(address) is { IsPc: true, Approved: true, SeesPlaying: true };

    private void Refresh()
    {
        lock (_gate)
        {
            var isNeeded = _wanting.Any(MaySee);
            _system.SetOn(isNeeded);
            var now = isNeeded && _system.Current is { } current ? Prepare(current) : null;
            foreach (var (address, sender) in _open) sender.Update(MaySee(address), now);
        }
        _apps.TellNew();
    }

    private PlayerNow? Prepare(SystemPlayer player)
    {
        var app = DeviceNotice.NameOf(player.App);
        var appId = NoticeText.Prepare(player.AppId, DeviceNotice.MaxAppId) ?? app;
        if (OwnApp.Is(appId, app)) return null;
        _apps.Add(appId, app);
        if (_rules.Hides(appId, app)) return null;
        var title = (app, NoticeText.Prepare(player.Title, Playing.MaxName), NoticeText.Prepare(player.Artist, Playing.MaxName));
        if (_track == 0 || title != _title) _track++;
        _title = title;
        _appId = player.AppId;
        var speed = Math.Round(player.Speed * Playing.NormalSpeed);
        var isCounting = speed >= 1;
        return new(new(player.IsPlaying ? PlayerState.Playing : PlayerState.Paused, app, _track, title.Item2, title.Item3,
            isCounting || !player.IsPlaying ? Milliseconds(player.Position, 0) : null, Milliseconds(player.Length, 1),
            isCounting ? (int)Math.Min(speed, Playing.MaxSpeed) : Playing.NormalSpeed, _pictures.Offer(player.Cover)) { Can = player.Can }, player.ReadAt);
    }

    private static int? Milliseconds(TimeSpan? time, int least) =>
        time?.TotalMilliseconds is { } value && value >= least && value <= int.MaxValue ? (int)value : null;
}
