namespace LazyControl.Core;

public enum ActivityKind { Connections, Control, Files, Managing, Permissions }

public enum ActivityEvent
{
    Paired,
    Removed,
    Connected,
    Disconnected,
    ControlBegan,
    ControlEnded,
    ControlledBegan,
    ControlledEnded,
    FilesArrived,
    FilesNotArrived,
    FilesArrivalCancelled,
    FilesSent,
    FilesNotSent,
    FilesNotAccepted,
    FilesSendingCancelled,
    LinkMade,
    LinkEnded,
    LockedHere,
    SleptHere,
    RangHere,
    RestartHere,
    ShutDownHere,
    LockSent,
    SleepSent,
    RingSent,
    RestartSent,
    ShutDownSent,
    PermissionOn,
    PermissionOff
}

public sealed record ActivityDevice(int Number, string Name);

public sealed record ActivityEntry(ActivityEvent Event, ActivityDevice? Device = null)
{
    public long Number { get; init; }
    public DateTimeOffset Time { get; init; }
    public DateTimeOffset Since { get; init; }
    public int Times { get; init; } = 1;
    public int? Files { get; init; }
    public long? Bytes { get; init; }
    public DevicePermission? Permission { get; init; }

    public ActivityKind Kind => Event switch
    {
        <= ActivityEvent.Disconnected => ActivityKind.Connections,
        <= ActivityEvent.ControlledEnded => ActivityKind.Control,
        <= ActivityEvent.LinkEnded => ActivityKind.Files,
        <= ActivityEvent.ShutDownSent => ActivityKind.Managing,
        _ => ActivityKind.Permissions
    };

    private bool ComesAndGoes => Event is ActivityEvent.Connected or ActivityEvent.Disconnected || Kind == ActivityKind.Control;

    public bool IsLike(ActivityEntry other) => Event == other.Event && Device?.Number == other.Device?.Number;

    public bool Repeats(ActivityEntry earlier, TimeSpan window) =>
        ComesAndGoes && IsLike(earlier) && Time >= earlier.Time && Time - earlier.Time <= window;

    public ActivityEntry After(ActivityEntry earlier) => this with { Number = earlier.Number, Since = earlier.Since, Times = earlier.Times + 1 };
}
