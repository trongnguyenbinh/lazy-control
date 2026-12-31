using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public enum ManageAction { Volume, Mute, Unmute, Ring, StopRing, Lock, Sleep, Restart, ShutDown, Cancel }

[JsonConverter(typeof(ManageNames<ManageResult>))]
public enum ManageResult { Accepted, Ending, Refused, Failed, Cancelled }

[JsonConverter(typeof(ManageNames<ManageReason>))]
public enum ManageReason { NotAllowed, Busy, Unavailable, Locked, Stopped, Error }

[JsonConverter(typeof(ManageNames<CountdownKind>))]
public enum CountdownKind { Restart, ShutDown }

public sealed class ManageNames<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) where T : struct, Enum;

public static class WakeAddress
{
    public const int MaxCount = 8;
    private const int Length = 12;
    private const byte GroupBit = 1;

    public static bool IsValid(string? address) => address is { Length: Length } && address.All(char.IsAsciiHexDigitLower)
        && address.Any(digit => digit != '0') && (Convert.FromHexString(address)[0] & GroupBit) == 0;
}

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ManageState(
    [property: JsonRequired] bool Allowed,
    int? Battery = null,
    bool? Charging = null,
    int? Volume = null,
    bool? Muted = null,
    bool? CanSleep = null,
    bool? Locked = null,
    bool? Ringing = null,
    CountdownKind? Countdown = null,
    IReadOnlyList<string>? Wake = null)
{
    private const int Full = 100;

    public static ManageState Denied { get; } = new(false);

    private bool IsComplete => CanSleep is not null && Locked is not null && Ringing is not null
        && IsPercent(Battery) && Battery is null == Charging is null
        && IsPercent(Volume) && Volume is null == Muted is null
        && (Countdown is not { } countdown || Enum.IsDefined(countdown))
        && Wake is { Count: <= WakeAddress.MaxCount } wake && wake.All(WakeAddress.IsValid);

    public ManageState OfPhone() => this with
    {
        Volume = null, Muted = null, CanSleep = Allowed ? false : null, Locked = Allowed ? false : null, Countdown = null, Wake = Allowed ? [] : null
    };

    public ManageState Checked() => (Allowed ? IsComplete : this == Denied)
        ? this
        : throw new InvalidDataException("The state of the PC is not valid.");

    internal static bool IsPercent(int? value) => value is null or >= 0 and <= Full;
}

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ManageCommand([property: JsonRequired] int Request, [property: JsonRequired] string Action, int? Value = null)
{
    private static readonly Dictionary<string, ManageAction> Actions = Enum.GetValues<ManageAction>().ToDictionary(NameOf);

    [JsonIgnore]
    public ManageAction? KnownAction => ActionOf(Action);

    [JsonIgnore]
    public bool IsValid => Request > 0 && Action is not null
        && (KnownAction != ManageAction.Volume || Value is not null && ManageState.IsPercent(Value));

    public static ManageAction? ActionOf(string name) => Actions.TryGetValue(name, out var action) ? action : null;

    public static ManageCommand Of(int request, ManageAction action, int? value) =>
        new(request, NameOf(action), action == ManageAction.Volume ? value : null);

    public ManageCommand Checked() => IsValid ? this : throw new InvalidDataException("The command is not valid.");

    private static string NameOf(ManageAction action) => JsonNamingPolicy.CamelCase.ConvertName(action.ToString());
}

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ManageReply(
    [property: JsonRequired] int Request, [property: JsonRequired] ManageResult Result, ManageReason? Reason = null)
{
    [JsonIgnore]
    public bool HasNoEffect => Result is ManageResult.Refused or ManageResult.Failed;

    public ManageReply Checked() => Request > 0 && Enum.IsDefined(Result) && HasNoEffect == Reason is not null
        && (Reason is not { } reason || Enum.IsDefined(reason))
        ? this
        : throw new InvalidDataException("The answer to a command is not valid.");
}
