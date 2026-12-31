using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public sealed record UiActivityDevice(int Number, string Name, int? Same);

public sealed record UiActivityEntry(long Number, ActivityKind Kind, string Icon, string Text, string? Name, int? Files, long? Bytes, string? Permission,
    int Times, DateTimeOffset Since, DateTimeOffset Time)
{
    public static UiActivityEntry From(ActivityEntry entry) => new(entry.Number, entry.Kind, IconOf(entry), KeyOf(entry), entry.Device?.Name, entry.Files, entry.Bytes,
        entry.Permission is { } permission ? LabelOf(permission) : null, entry.Times, entry.Since, entry.Time);

    public static string LabelOf(DevicePermission permission) => $"tile.{JsonNamingPolicy.CamelCase.ConvertName($"{permission}")}";

    private static string KeyOf(ActivityEntry entry) => entry switch
    {
        { Files: 1 } => $"activity.{entry.Event}.one",
        { Event: ActivityEvent.LinkMade, Files: null } => $"activity.{entry.Event}.text",
        _ => $"activity.{entry.Event}"
    };

    private static string IconOf(ActivityEntry entry) => entry.Event switch
    {
        ActivityEvent.Paired => "add",
        ActivityEvent.Removed => "remove",
        ActivityEvent.FilesArrived or ActivityEvent.FilesNotArrived or ActivityEvent.FilesArrivalCancelled => "incoming",
        ActivityEvent.LinkMade or ActivityEvent.LinkEnded => "qr",
        ActivityEvent.LockedHere or ActivityEvent.LockSent => "lock",
        ActivityEvent.SleptHere or ActivityEvent.SleepSent => "sleep",
        ActivityEvent.RangHere or ActivityEvent.RingSent => "ring",
        ActivityEvent.RestartHere or ActivityEvent.RestartSent => "restart",
        ActivityEvent.ShutDownHere or ActivityEvent.ShutDownSent => "shutDown",
        _ => entry.Kind switch
        {
            ActivityKind.Connections => "nearby",
            ActivityKind.Control => "mouse",
            ActivityKind.Files => "outgoing",
            _ => "firewall"
        }
    };
}

public sealed record UiActivity(bool HasEntries, ActivityKind? Kind, int? Device, IReadOnlyList<UiActivityDevice> Devices, IReadOnlyList<UiActivityEntry> Entries)
{
    public string Type => "activity";
}

public sealed class ActivityPage : IDisposable
{
    private readonly ActivityLog _log;
    private readonly ActivityDevices _devices;
    private readonly Action<Action> _onWindow;
    private readonly Action<string> _post;
    private ActivityKind? _kind;
    private int? _device;
    private volatile bool _isOpen;
    private int _isWaiting;

    public ActivityPage(ActivityLog log, ActivityDevices devices, Action<Action> onWindow, Action<string> post)
    {
        _log = log;
        _devices = devices;
        _onWindow = onWindow;
        _post = post;
        log.Changed += Refresh;
    }

    public void Handle(ActivityCommand command)
    {
        switch (command.Action)
        {
            case ActivityAction.Open:
                _isOpen = command.Enabled;
                (_kind, _device) = (null, null);
                Refresh();
                break;
            case ActivityAction.Filter:
                (_kind, _device) = (command.Kind, command.Device);
                Refresh();
                break;
            case ActivityAction.Clear:
                _log.Clear();
                _onWindow(() => Post(new { type = "activityCleared" }));
                break;
        }
    }

    public void Dispose()
    {
        _isOpen = false;
        _log.Changed -= Refresh;
    }

    private void Refresh()
    {
        if (_isOpen && Interlocked.Exchange(ref _isWaiting, 1) == 0) _onWindow(Show);
    }

    private void Show()
    {
        Interlocked.Exchange(ref _isWaiting, 0);
        Post(View());
    }

    private UiActivity View()
    {
        var entries = _log.Entries.Select(entry => (Entry: entry, Device: entry.Device is { } device ? _devices.NowOf(device.Number) : (int?)null)).ToList();
        var devices = entries.Where(shown => shown.Device is not null).DistinctBy(shown => shown.Device)
            .OrderBy(shown => shown.Device).GroupBy(shown => shown.Entry.Device!.Name, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(same => same.Key, StringComparer.CurrentCultureIgnoreCase)
            .SelectMany(same => same.Select((shown, index) =>
                new UiActivityDevice(shown.Device!.Value, shown.Entry.Device!.Name, same.Count() > 1 ? index + 1 : null))).ToList();
        if (_device is { } chosen) _device = _devices.NowOf(chosen);
        if (devices.All(device => device.Number != _device)) _device = null;
        return new(entries.Count > 0, _kind, _device, devices, entries
            .Where(shown => (_kind is null || shown.Entry.Kind == _kind) && (_device is null || shown.Device == _device))
            .Select(shown => UiActivityEntry.From(shown.Entry)).ToList());
    }

    private void Post(object message)
    {
        if (_isOpen) _post(JsonSerializer.Serialize(message, UiJson.Options));
    }
}
