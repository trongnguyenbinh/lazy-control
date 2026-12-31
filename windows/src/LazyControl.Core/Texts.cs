using System.Text.Json;

namespace LazyControl.Core;

public enum MessageId
{
    Starting,
    Ready,
    StartFailed,
    NoBluetooth,
    PeripheralUnsupported,
    BluetoothOff,
    BluetoothRejected,
    BluetoothStopped,
    DeviceListFailed,
    ReplyFailed,
    NoDevice,
    ReturnedAfterError,
    ReleaseFailed,
    PointerLocked,
    PointerUnlocked,
    CalibrationIncomplete,
    SettingsFailed,
    PreferenceFailed,
    PasteSkipped,
    PasteEmpty,
    PasteFailed,
    PasteCut,
    PasteCutAndSkipped,
    HookRefreshFailed,
    HookLost,
    InputFailed,
    PcMismatch,
    PcUpdate,
    PcRefused,
    PcTakenBack,
    PcBlocked,
    LinkFailed,
    ClipboardTooLarge,
    ClipboardFailed,
    ReadyForPcs,
    LinkStartFailed,
    PcAddressWrong,
    PcPaired,
    PcPairFailed,
    FirewallAllowed,
    FirewallFailed,
    FilesArrived,
    FilesIncomplete,
    FilesRefused,
    FilesDiskFull,
    FilesNotSent,
    FolderFailed,
    ShelfFull,
    PasteTooLong,
    CopyUnreadable,
    OfferIncomplete,
    ManageNotAllowed,
    ManageBusy,
    ManageUnavailable,
    ManageFailed,
    ManageNotConfirmed,
    ManageStopped,
    ManageLocked,
    WakeFailed,
    PhoneCannotRing,
    PhoneControlOff,
    PhoneLocked,
    PhoneRefused,
    PhoneTakenBack,
    PhoneBlocked,
    PhoneMouseOnly,
    PhoneFlooded,
    BluetoothWayMissing,
    NetworkWayMissing,
    NoticesTooMany,
    PlayerTooMany,
    NotWhileControlled
}

public sealed record StatusMessage(MessageId Id, string Detail = "");

public sealed class Texts
{
    private const string English = "en";
    private const string Vietnamese = "vi";
    private const string Placeholder = "{0}";

    private Texts(string language, IReadOnlyDictionary<string, string> entries)
    {
        Language = language;
        Entries = entries;
    }

    public static IReadOnlyList<string> Languages { get; } = [English, Vietnamese];

    public string Language { get; }
    public IReadOnlyDictionary<string, string> Entries { get; }

    public string this[string key] => Entries[key];

    public static Texts For(string? language)
    {
        var chosen = Languages.FirstOrDefault(candidate => candidate == language) ?? English;
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream($"strings.{chosen}.json")!;
        return new(chosen, JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!);
    }

    public string Format(string key, string value) => this[key].Replace(Placeholder, value);

    public string Describe(StatusMessage message) => Format($"message.{message.Id}", message.Detail);
}
