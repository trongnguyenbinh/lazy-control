namespace LazyControl.Core;

public sealed class NoticeSharing : IDisposable
{
    private readonly DeviceProfileStore _profiles;
    private readonly PictureExchange _pictures;

    public NoticeSharing(IPcPort port, DeviceProfileStore profiles, NoticeRules rules, ISystemNotices notices, ISystemPlayers players,
        Func<byte[], byte[]?> decode, TimeProvider clock)
    {
        _profiles = profiles;
        Rules = rules;
        _pictures = new(port, profiles, clock, decode);
        var ownApps = new SeenApps();
        Out = new(port, profiles, notices, rules, _pictures, ownApps, clock);
        In = new(port, profiles, rules, _pictures, new(), clock);
        PlayersOut = new(port, profiles, players, rules, _pictures, ownApps, clock);
        PlayersIn = new(port, profiles, _pictures, clock);
        _pictures.HasNamed = (address, name) => Out.HasNamed(address, name) || PlayersOut.HasNamed(address, name);
        _pictures.Changed += () => Changed?.Invoke();
        ownApps.Changed += RaiseChanged;
        In.Arrived += Out.RememberFromViewer;
        In.Changed += () => Changed?.Invoke();
        In.Notice += message => Notice?.Invoke(message);
        PlayersIn.Changed += () => Changed?.Invoke();
        PlayersIn.Notice += message => Notice?.Invoke(message);
        rules.Changed += RaiseChanged;
        profiles.Changed += ForgetPictures;
    }

    public NoticeRules Rules { get; }
    public NoticesIn In { get; }
    public NoticesOut Out { get; }
    public PlayersIn PlayersIn { get; }
    public PlayersOut PlayersOut { get; }

    public event Action? Changed;
    public event Action<StatusMessage>? Notice;

    public void SetSharesNotices(bool on)
    {
        Out.SetOn(on);
        In.SetOn(on);
        ForgetPictures();
        RaiseChanged();
    }

    public void SetShowsPlayers(bool on)
    {
        PlayersIn.SetOn(on);
        ForgetPictures();
        RaiseChanged();
    }

    public byte[]? PictureOf(string address, string? name) => _pictures.Find(address, name);

    public void Dispose()
    {
        Rules.Changed -= RaiseChanged;
        _profiles.Changed -= ForgetPictures;
        In.Dispose();
        Out.Dispose();
        PlayersIn.Dispose();
        PlayersOut.Dispose();
        _pictures.Dispose();
    }

    private void RaiseChanged() => Changed?.Invoke();

    private void ForgetPictures()
    {
        foreach (var address in _pictures.Holders.Where(address => !In.Takes(address) && !PlayersIn.Takes(address))) _pictures.Forget(address);
    }
}
