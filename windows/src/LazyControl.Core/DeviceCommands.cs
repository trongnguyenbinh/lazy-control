using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public static class UiJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };
}

public sealed record UiCommand
{
    public string? Action { get; init; }
    public string? Address { get; init; }
    public string? Monitor { get; init; }
    public ScreenEdge? Edge { get; init; }
    public double? Speed { get; init; }
    public bool? Enabled { get; init; }
    public string? Language { get; init; }
    public string? Theme { get; init; }
    public string? Group { get; init; }
    public string? Host { get; init; }
    public string? Digits { get; init; }
    public int? Number { get; init; }
    public int? Value { get; init; }
    public string? With { get; init; }
    public DeviceWay? Way { get; init; }
    public CrossingKey? Key { get; init; }

    public static UiCommand? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<UiCommand>(json, UiJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed class DeviceCommands(DeviceProfileStore profiles, Func<ScreenLayout> layout, Func<string, string?> connectedName,
    Func<bool>? isGuarded = null)
{
    private const string Approve = "approve";
    private const string Revoke = "revoke";
    private const string Place = "place";
    private const string Unplace = "unplace";
    private const string Speed = "speed";
    private const string SwapCtrlCmd = "swapCtrlCmd";
    private const string ReverseScroll = "reverseScroll";
    private const string ControlsThisPc = "controlsThisPc";
    private const string AllowControl = "allowControl";
    private const string SendsClipboard = "sendsClipboard";
    private const string ReceivesClipboard = "receivesClipboard";
    private const string SendsFiles = "sendsFiles";
    private const string ReceivesFiles = "receivesFiles";
    private const string ManagesThisPc = "managesThisPc";
    private const string ReceivesNotices = "receivesNotices";
    private const string RepliesToNotices = "repliesToNotices";
    private const string SendsNotices = "sendsNotices";
    private const string SeesPlaying = "seesPlaying";
    private const string Join = "join";
    private const string Separate = "separate";
    private const string Way = "way";

    public static IReadOnlyList<double> Speeds { get; } = [0.5, 0.75, 1, 1.25, 1.5, 2, 3];

    public static bool GivesRight(UiCommand command) => command is { Action: Approve or AllowControl } or
    {
        Enabled: true,
        Action: ControlsThisPc or SendsClipboard or ReceivesClipboard or SendsFiles or ReceivesFiles or ManagesThisPc
            or ReceivesNotices or RepliesToNotices or SendsNotices or SeesPlaying
    };

    public bool Apply(UiCommand command)
    {
        if (command.Address is not { } address || GivesRight(command) && isGuarded?.Invoke() == true) return false;
        return command switch
        {
            { Action: Approve } => ApproveNew(address),
            { Action: Join, With: { } with } => profiles.Join(address, with),
            { Action: Separate } => profiles.Separate(address),
            { Action: Way, Way: { } way } => profiles.SetWay(address, way),
            { Action: Revoke } => profiles.For(address) is { Approved: true } && profiles.Remove(address),
            { Action: Place or Unplace } => Update(profiles.DeviceOf(address)?.Address ?? address, command),
            _ => Update(address, command)
        };
    }

    private bool Update(string address, UiCommand command) => profiles.Update(address, saved => Changed(saved, command));

    private bool ApproveNew(string address) => !DeviceProfile.IsPcAddress(address) && connectedName(address) is { } name
        && profiles.Update(address, saved => (saved ?? new DeviceProfile(address, name)).Approve());

    private DeviceProfile? Changed(DeviceProfile? saved, UiCommand command)
    {
        if (saved is not { Approved: true } profile) return null;
        if (profile.IsPhone && command.Action is not (ControlsThisPc or AllowControl or SendsClipboard or ReceivesClipboard or SendsFiles or ReceivesFiles or ManagesThisPc
            or ReceivesNotices or RepliesToNotices or SendsNotices or SeesPlaying or Place or Unplace or Speed or ReverseScroll)) return null;
        return command switch
        {
            { Action: Place, Monitor: { } monitor, Edge: { } edge } when Enum.IsDefined(edge) && layout().IsOuter(monitor, edge)
                => profile.PlacedAt(monitor, edge),
            { Action: Unplace } => profile.Unplaced(),
            { Action: Speed, Speed: { } speed } when Speeds.Contains(speed) => profile.WithSpeed(speed),
            { Action: SwapCtrlCmd, Enabled: { } enabled } => profile.WithSwapCtrlCmd(enabled),
            { Action: ReverseScroll, Enabled: { } enabled } => profile.WithReverseScroll(enabled),
            { Action: ControlsThisPc, Enabled: { } enabled } when profile.IsPc => profile.WithControlsThisPc(enabled),
            { Action: AllowControl } when profile.IsStoppedPhone => profile.AllowedAgain(),
            { Action: SendsClipboard, Enabled: { } enabled } when profile.IsPc => profile.WithSendsClipboard(enabled),
            { Action: ReceivesClipboard, Enabled: { } enabled } when profile.IsPc => profile.WithReceivesClipboard(enabled),
            { Action: SendsFiles, Enabled: { } enabled } when profile.IsPc => profile.WithSendsFiles(enabled),
            { Action: ReceivesFiles, Enabled: { } enabled } when profile.IsPc => profile.WithReceivesFiles(enabled),
            { Action: ManagesThisPc, Enabled: { } enabled } when profile.IsPc => profile.WithManagesThisPc(enabled),
            { Action: ReceivesNotices, Enabled: { } enabled } when profile.IsPc => profile.WithReceivesNotices(enabled),
            { Action: RepliesToNotices, Enabled: { } enabled } when profile.IsPc => profile.WithRepliesToNotices(enabled),
            { Action: SendsNotices, Enabled: { } enabled } when profile.IsPc => profile.WithSendsNotices(enabled),
            { Action: SeesPlaying, Enabled: { } enabled } when profile.IsPc => profile.WithSeesPlaying(enabled),
            _ => null
        };
    }
}
