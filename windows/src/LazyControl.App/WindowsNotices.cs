using System.Globalization;
using LazyControl.Core;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace LazyControl;

public sealed class WindowsNotices : ISystemNotices
{
    private const int LogoSide = 64;
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);
    private readonly object _gate = new();
    private readonly Timer _timer;
    private readonly Dictionary<string, byte[]?> _icons = [];
    private IReadOnlyList<SystemNotice>? _present;
    private NoticeAccess? _access;
    private bool _isOn;
    private int _isReading;

    public WindowsNotices() => _timer = new(_ => _ = ReadAsync());

    public NoticeAccess Access
    {
        get
        {
            lock (_gate) return _access ??= ReadAccess();
        }
    }

    public IReadOnlyList<SystemNotice>? Present
    {
        get
        {
            lock (_gate) return _present;
        }
    }

    public event Action? Changed;

    public void SetOn(bool on)
    {
        lock (_gate)
        {
            if (_isOn == on) return;
            _isOn = on;
            if (!on) _present = null;
            _timer.Change(on ? TimeSpan.Zero : Timeout.InfiniteTimeSpan, on ? ReadInterval : Timeout.InfiniteTimeSpan);
        }
    }

    public void Check()
    {
        if (Keep(ReadAccess())) Changed?.Invoke();
    }

    public async Task AskAsync()
    {
        try
        {
            await UserNotificationListener.Current.RequestAccessAsync();
        }
        catch (Exception)
        {
            Keep(NoticeAccess.NotAvailable);
            Changed?.Invoke();
            return;
        }
        Check();
    }

    public bool Dismiss(string key)
    {
        try
        {
            if (ReadAccess() != NoticeAccess.Allowed || !uint.TryParse(key, CultureInfo.InvariantCulture, out var id)) return false;
            UserNotificationListener.Current.RemoveNotification(id);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void Dispose()
    {
        SetOn(false);
        _timer.Dispose();
    }

    private static NoticeAccess ReadAccess()
    {
        try
        {
            return UserNotificationListener.Current.GetAccessStatus() switch
            {
                UserNotificationListenerAccessStatus.Allowed => NoticeAccess.Allowed,
                UserNotificationListenerAccessStatus.Denied => NoticeAccess.Refused,
                _ => NoticeAccess.NotAsked
            };
        }
        catch (Exception)
        {
            return NoticeAccess.NotAvailable;
        }
    }

    private bool Keep(NoticeAccess access)
    {
        lock (_gate)
        {
            if (_access == access) return false;
            _access = access;
            if (access != NoticeAccess.Allowed) _present = null;
            return true;
        }
    }

    private async Task ReadAsync()
    {
        if (Interlocked.Exchange(ref _isReading, 1) == 1) return;
        try
        {
            var hasChanged = Keep(ReadAccess());
            if (Access == NoticeAccess.Allowed) hasChanged |= Keep(await ReadPresentAsync());
            if (hasChanged) Changed?.Invoke();
        }
        finally
        {
            Interlocked.Exchange(ref _isReading, 0);
        }
    }

    private bool Keep(IReadOnlyList<SystemNotice>? present)
    {
        lock (_gate)
        {
            if (!_isOn || present is null || _access != NoticeAccess.Allowed || _present is not null && _present.SequenceEqual(present)) return false;
            _present = present;
            return true;
        }
    }

    private async Task<IReadOnlyList<SystemNotice>?> ReadPresentAsync()
    {
        try
        {
            List<SystemNotice> present = [];
            foreach (var notification in await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast))
                if (await ReadAsync(notification) is { } notice) present.Add(notice);
            return [.. present.OrderBy(notice => notice.Time)];
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<SystemNotice?> ReadAsync(UserNotification notification)
    {
        try
        {
            var app = notification.AppInfo;
            var texts = notification.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements()
                .Select(element => element.Text).Where(text => !string.IsNullOrWhiteSpace(text)).ToList() ?? [];
            return new($"{notification.Id}", app.AppUserModelId, app.DisplayInfo.DisplayName, texts.FirstOrDefault(),
                texts.Count > 1 ? string.Join("\n", texts.Skip(1)) : null, notification.CreationTime, await IconOfAsync(app));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<byte[]?> IconOfAsync(AppInfo app)
    {
        if (_icons.TryGetValue(app.AppUserModelId, out var known)) return known;
        byte[]? icon = null;
        try
        {
            icon = await SmallPng.ReadAsync(app.DisplayInfo.GetLogo(new Size(LogoSide, LogoSide)));
        }
        catch (Exception)
        {
            icon = null;
        }
        return _icons[app.AppUserModelId] = icon;
    }
}
