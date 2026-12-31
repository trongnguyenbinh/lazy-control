using LazyControl.Core;

namespace LazyControl;

public sealed class NoticeCenter : IDisposable
{
    private const string SharedValue = "SharedNotices";
    private const string PlayersValue = "ShownPlayers";
    private const string QuietValue = "QuietNotices";
    private readonly AppInstance _instance;
    private readonly ISystemNotices _system;
    private readonly Func<string, string?> _nameOf;
    private readonly Func<bool> _isFullScreen;
    private volatile bool _isLocked;

    public NoticeCenter(AppInstance instance, NoticeSharing sharing, ISystemNotices system, Func<string, string?> nameOf, Func<bool> isFullScreen)
    {
        _instance = instance;
        _system = system;
        _nameOf = nameOf;
        _isFullScreen = isFullScreen;
        Sharing = sharing;
        IsShared = instance.ReadSwitch(SharedValue);
        ShowsPlayers = instance.ReadSwitch(PlayersValue);
        IsQuiet = instance.ReadSwitch(QuietValue);
        sharing.In.Announced += Announce;
        system.Changed += RaiseChanged;
        sharing.SetSharesNotices(IsShared);
        sharing.SetShowsPlayers(ShowsPlayers);
    }

    public NoticeSharing Sharing { get; }
    public bool IsShared { get; private set; }
    public bool ShowsPlayers { get; private set; }
    public bool IsQuiet { get; private set; }
    public bool HasUnseen { get; private set; }
    public bool IsHeldBack => IsQuiet || _isLocked;
    public NoticeAccess Access => _system.Access;
    public (string Address, int Id)? Requested { get; private set; }

    public event Action? Changed;
    public event Action<NoticeCard>? CardRequested;
    public event Action? ReplyRequested;

    public void SetShared(bool isShared)
    {
        _instance.Write(SharedValue, isShared ? 1 : 0);
        IsShared = isShared;
        Sharing.SetSharesNotices(isShared);
        RaiseChanged();
    }

    public void SetShowsPlayers(bool shows)
    {
        _instance.Write(PlayersValue, shows ? 1 : 0);
        ShowsPlayers = shows;
        Sharing.SetShowsPlayers(shows);
        RaiseChanged();
    }

    public void SetQuiet(bool isQuiet)
    {
        _instance.Write(QuietValue, isQuiet ? 1 : 0);
        IsQuiet = isQuiet;
        RaiseChanged();
    }

    public void SetLocked(bool isLocked) => _isLocked = isLocked;

    public Task AskAccessAsync() => _system.AskAsync();

    public void See()
    {
        _system.Check();
        if (!HasUnseen) return;
        HasUnseen = false;
        RaiseChanged();
    }

    public void Request(string address, int id)
    {
        Requested = (address, id);
        ReplyRequested?.Invoke();
        RaiseChanged();
    }

    public (string Address, int Id)? TakeRequest()
    {
        var requested = Requested;
        Requested = null;
        return requested;
    }

    public void Dispose()
    {
        Sharing.In.Announced -= Announce;
        _system.Changed -= RaiseChanged;
        _system.Dispose();
    }

    private void Announce(string address, DeviceNotice notice)
    {
        if (IsQuiet) return;
        if (!_isLocked && !_isFullScreen())
        {
            CardRequested?.Invoke(new(address, _nameOf(address) ?? "", notice));
            return;
        }
        HasUnseen = true;
        RaiseChanged();
    }

    private void RaiseChanged() => Changed?.Invoke();
}
