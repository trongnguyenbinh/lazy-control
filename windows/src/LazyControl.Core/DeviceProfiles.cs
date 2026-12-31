using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public enum DevicePermission
{
    ControlsThisPc, ManagesThisPc, ReceivesClipboard, SendsClipboard, ReceivesFiles, SendsFiles, ReceivesNotices, RepliesToNotices, SendsNotices, SeesPlaying, SeesThisPc
}

public sealed record DeviceProfile(string Address, string Name)
{
    private const string PcPrefix = "pc:";
    private const int MaxHostLength = 270;
    private const int MaxSize = 1_000_000;
    private const double MinSpeed = 0.1;
    private const double MaxSpeed = 10;
    private const double MaxAwayFactor = 10;
    private const double MaxReturnMargin = 0.5;
    private const double DefaultSpeed = 1;
    private const double DefaultAwayFactor = 2.4;
    private const double DefaultReturnMargin = 0.04;

    public bool Approved { get; init; }
    public string? Monitor { get; init; }
    public ScreenEdge? Edge { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public double Speed { get; init; } = DefaultSpeed;
    public double AwayFactor { get; init; } = DefaultAwayFactor;
    public double ReturnMargin { get; init; } = DefaultReturnMargin;
    public bool SwapCtrlCmd { get; init; }
    public bool ReverseScroll { get; init; }
    public string? Host { get; init; }
    public bool ControlsThisPc { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ControlStopped { get; init; }

    public bool SendsClipboard { get; init; }
    public bool ReceivesClipboard { get; init; }
    public bool SendsFiles { get; init; }
    public bool ReceivesFiles { get; init; }
    public bool ManagesThisPc { get; init; }
    public bool ReceivesNotices { get; init; }
    public bool RepliesToNotices { get; init; }
    public bool SendsNotices { get; init; }
    public bool SeesPlaying { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SeesThisPc { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SeeingStopped { get; init; }

    [JsonConverter(typeof(DeviceKindConverter)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DeviceKind Kind { get; init; }

    [JsonConverter(typeof(DeviceJoinConverter)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DeviceJoin? Join { get; init; }

    [JsonConverter(typeof(WakeAddressList))]
    public IReadOnlyList<string> WakeAddresses { get; init; } = [];

    [JsonIgnore]
    public bool MayControlThisPc => Approved && ControlsThisPc && !(IsPhone && ControlStopped);

    [JsonIgnore]
    public bool MaySeeThisPc => IsPc && !IsPhone && Approved && SeesThisPc && !SeeingStopped;

    [JsonIgnore]
    public bool CanWake => IsPc && Approved && WakeAddresses.Count > 0;

    [JsonIgnore]
    public bool HasWrongWakeAddresses => WakeAddresses.Count != Usable(WakeAddresses).Count;

    [JsonIgnore]
    public bool IsPc => IsPcAddress(Address);

    [JsonIgnore]
    public bool IsPhone => IsPc && Kind == DeviceKind.Phone;

    [JsonIgnore]
    public bool IsAllowedPhone => IsPhone && MayControlThisPc;

    [JsonIgnore]
    public bool IsStoppedPhone => IsPhone && ControlsThisPc && ControlStopped;

    [JsonIgnore]
    public bool CanBeCalibrated => Approved && !IsPhone;

    [JsonIgnore]
    public bool IsReady => IsPc || IsCalibrated;

    [JsonIgnore]
    public string PcId => PcIdOf(Address);

    [JsonIgnore]
    public bool IsCalibrated => Width > 0 && Height > 0;

    [JsonIgnore]
    public bool IsValid => !string.IsNullOrWhiteSpace(Address) && !string.IsNullOrWhiteSpace(Name)
        && (Edge is not { } edge || Enum.IsDefined(edge))
        && Width is >= 0 and <= MaxSize && Height is >= 0 and <= MaxSize
        && Speed is >= MinSpeed and <= MaxSpeed
        && AwayFactor is >= 1 and <= MaxAwayFactor
        && ReturnMargin is >= 0 and <= MaxReturnMargin
        && Host is not { Length: > MaxHostLength };

    public static bool IsPcAddress(string address) => address.StartsWith(PcPrefix, StringComparison.Ordinal);

    public static string PcAddress(string id) => PcPrefix + id;

    public static string PcIdOf(string address) => address[PcPrefix.Length..];

    public bool MayJoin(DeviceProfile network) => Approved && !IsPc && network is { Approved: true, IsPhone: true };

    public bool IsJoinedWith(string address) => Join?.With == address;

    public bool IsAddress(string name) => name == Address || IsPc && name == PcId;

    public bool Has(DevicePermission permission) => permission switch
    {
        DevicePermission.ControlsThisPc => ControlsThisPc,
        DevicePermission.ManagesThisPc => ManagesThisPc,
        DevicePermission.ReceivesClipboard => ReceivesClipboard,
        DevicePermission.SendsClipboard => SendsClipboard,
        DevicePermission.ReceivesFiles => ReceivesFiles,
        DevicePermission.SendsFiles => SendsFiles,
        DevicePermission.ReceivesNotices => ReceivesNotices,
        DevicePermission.RepliesToNotices => RepliesToNotices,
        DevicePermission.SendsNotices => SendsNotices,
        DevicePermission.SeesPlaying => SeesPlaying,
        DevicePermission.SeesThisPc => SeesThisPc,
        _ => throw new ArgumentOutOfRangeException(nameof(permission))
    };

    public IReadOnlyList<DevicePermission> PermissionsChangedSince(DeviceProfile earlier) =>
        Enum.GetValues<DevicePermission>().Where(permission => Has(permission) != earlier.Has(permission)).ToList();

    public DeviceProfile Approve() => this with { Approved = true };

    public DeviceProfile Limited() => !IsPhone ? this : this with { SwapCtrlCmd = false, WakeAddresses = [], SeesThisPc = false, SeeingStopped = false };

    public DeviceProfile LimitedAfter(DeviceProfile? earlier) => earlier is null || earlier.IsPhone == IsPhone ? Limited() : Limited() with
    {
        ControlsThisPc = false, ControlStopped = false, SendsClipboard = false, ReceivesClipboard = false, ManagesThisPc = false,
        ReceivesNotices = false, RepliesToNotices = false, SendsNotices = false, SeesPlaying = false, SeesThisPc = false, SeeingStopped = false
    };

    public DeviceProfile Revoked() => Unplaced() with
    {
        Approved = false, ControlsThisPc = false, ControlStopped = false, SendsClipboard = false, ReceivesClipboard = false, SendsFiles = false, ReceivesFiles = false,
        ManagesThisPc = false, ReceivesNotices = false, RepliesToNotices = false, SendsNotices = false, SeesPlaying = false, SeesThisPc = false, SeeingStopped = false, WakeAddresses = [], Join = null
    };

    public DeviceProfile WithControlsThisPc(bool controls) => this with { ControlsThisPc = controls, ControlStopped = false };

    public DeviceProfile Stopped() => this with { ControlStopped = true };

    public DeviceProfile AllowedAgain() => this with { ControlStopped = false };

    public DeviceProfile WithSendsClipboard(bool sends) => this with { SendsClipboard = sends };

    public DeviceProfile WithReceivesClipboard(bool receives) => this with { ReceivesClipboard = receives };

    public DeviceProfile WithSendsFiles(bool sends) => this with { SendsFiles = sends };

    public DeviceProfile WithReceivesFiles(bool receives) => this with { ReceivesFiles = receives };

    public DeviceProfile WithManagesThisPc(bool manages) => this with { ManagesThisPc = manages };

    public DeviceProfile WithReceivesNotices(bool receives) => this with { ReceivesNotices = receives };

    public DeviceProfile WithRepliesToNotices(bool replies) => this with { RepliesToNotices = replies };

    public DeviceProfile WithSendsNotices(bool sends) => this with { SendsNotices = sends };

    public DeviceProfile WithSeesPlaying(bool sees) => this with { SeesPlaying = sees };

    public DeviceProfile WithSeesThisPc(bool sees) => this with { SeesThisPc = sees, SeeingStopped = false };

    public DeviceProfile WithSeeingStopped() => this with { SeeingStopped = true };

    public DeviceProfile WithoutWrongWakeAddresses() => HasWrongWakeAddresses ? this with { WakeAddresses = Usable(WakeAddresses) } : this;

    public DeviceProfile? LearnWakeAddresses(ManageState state)
    {
        if (!IsPc || IsPhone || !Approved) return null;
        var learned = state.Allowed ? Usable(state.Wake ?? []) : [];
        return state.Allowed && learned.Count == 0 || learned.SequenceEqual(WakeAddresses) ? null : this with { WakeAddresses = learned };
    }

    public DeviceProfile PairedAt(string name, string host) => this with { Name = name, Host = host, Approved = true };

    public DeviceProfile PlacedAt(string monitor, ScreenEdge edge) => this with { Monitor = monitor, Edge = edge };

    public DeviceProfile Unplaced() => this with { Monitor = null, Edge = null };

    public DeviceProfile Calibrated(int width, int height) => this with { Width = width, Height = height };

    public DeviceProfile Rotated() => this with { Width = Height, Height = Width };

    public DeviceProfile WithSpeed(double speed) => this with { Speed = speed };

    public DeviceProfile WithSwapCtrlCmd(bool enabled) => this with { SwapCtrlCmd = enabled };

    public DeviceProfile WithReverseScroll(bool enabled) => this with { ReverseScroll = enabled };

    private static List<string> Usable(IReadOnlyList<string> addresses) =>
        addresses.Where(WakeAddress.IsValid).Distinct().Take(WakeAddress.MaxCount).ToList();
}

public sealed class WakeAddressList : JsonConverter<IReadOnlyList<string>>
{
    private const string Unreadable = "";
    private const char Quote = '"';

    public override bool HandleNull => true;

    public override IReadOnlyList<string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var saved = JsonElement.ParseValue(ref reader);
        return saved.ValueKind == JsonValueKind.Array ? saved.EnumerateArray().Select(TextOf).ToList() : [Unreadable];
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<string> value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, options);

    private static string TextOf(JsonElement entry) => entry.ValueKind == JsonValueKind.String ? entry.GetRawText().Trim(Quote) : Unreadable;
}

public sealed class DeviceProfileStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _path;
    private readonly object _updating = new();
    private readonly object _gate = new();
    private readonly Dictionary<string, DeviceProfile> _profiles = [];
    private volatile bool _loaded;
    private volatile bool _damaged;

    public DeviceProfileStore(string path)
    {
        _path = path;
        try
        {
            EnsureLoaded();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _loaded = false;
        }
    }

    public event Action? Changed;

    public bool IsLoaded => _loaded;

    public bool IsIncomplete => !_loaded || _damaged;

    public DeviceProfile? For(string address)
    {
        lock (_gate) return _profiles.GetValueOrDefault(address);
    }

    public IReadOnlyList<DeviceProfile> All()
    {
        lock (_gate) return _profiles.Values.OrderBy(profile => profile.Address, StringComparer.Ordinal).ToList();
    }

    public DeviceProfile? At(string monitor, ScreenEdge edge)
    {
        lock (_gate) return _profiles.Values.FirstOrDefault(p => p.Monitor == monitor && p.Edge == edge);
    }

    public KnownDevice? DeviceOf(string address)
    {
        lock (_gate) return _profiles.GetValueOrDefault(address) is { } profile ? KnownDevice.Of(profile, _profiles) : null;
    }

    public KnownDevice? DeviceAt(string monitor, ScreenEdge edge)
    {
        lock (_gate) return At(monitor, edge) is { } profile ? KnownDevice.Of(profile, _profiles) : null;
    }

    public IReadOnlyList<KnownDevice> Devices()
    {
        lock (_gate) return All().Select(profile => KnownDevice.Of(profile, _profiles)).DistinctBy(device => device.Address).ToList();
    }

    public IReadOnlyList<DeviceProfile> CandidatesFor(string address)
    {
        if (DeviceOf(address) is not { IsJoined: false } asked) return [];
        return Devices().Where(device => !device.IsJoined && KnownDevice.Join(asked.Parts[0], device.Parts[0]) is not null)
            .Select(device => device.Parts[0])
            .OrderByDescending(profile => string.Equals(profile.Name, asked.Name, StringComparison.OrdinalIgnoreCase))
            .ThenBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public bool Join(string address, string with) => Change(() =>
        DeviceOf(address) is { IsJoined: false } one && DeviceOf(with) is { IsJoined: false } other
            ? KnownDevice.Join(one.Parts[0], other.Parts[0])?.Parts
            : null);

    public bool Separate(string address) => ChangeJoin(address, _ => null);

    public bool SetWay(string address, DeviceWay way) => ChangeJoin(address, join => join with { Way = way });

    public bool Remove(string address) => Change(() => DeviceOf(address)?.Removed());

    public void Save(DeviceProfile profile) => Update(profile.Address, _ => profile);

    public bool Update(string address, Func<DeviceProfile?, DeviceProfile?> change) =>
        Change(() => change(_profiles.GetValueOrDefault(address)) is { } profile ? [profile] : null);

    private bool ChangeJoin(string address, Func<DeviceJoin, DeviceJoin?> change) => Change(() =>
        DeviceOf(address) is { IsJoined: true, Network: { Join: { } join } network } ? [network with { Join = change(join) }] : null);

    private bool Change(Func<IReadOnlyList<DeviceProfile>?> change)
    {
        LoadLate();
        var changed = false;
        try
        {
            lock (_updating)
            {
                if (change() is not { } profiles) return false;
                changed = true;
                Put(profiles);

                SafeFile.Write(_path, JsonSerializer.Serialize(_profiles.Values.ToList(), Options));
                return true;
            }
        }
        finally
        {
            if (changed) Changed?.Invoke();
        }
    }

    private void LoadLate()
    {
        lock (_updating)
        {
            if (_loaded) return;
            EnsureLoaded();
        }
        Changed?.Invoke();
    }

    private void Put(IReadOnlyList<DeviceProfile> profiles)
    {
        lock (_gate)
        {
            foreach (var profile in profiles) Put(profile.LimitedAfter(_profiles.GetValueOrDefault(profile.Address)));
            CheckJoins();
        }
    }

    private void Put(DeviceProfile profile)
    {
        if (profile.Edge is not null)
            foreach (var other in _profiles.Values.Where(p => p.Address != profile.Address
                         && p.Monitor == profile.Monitor && p.Edge == profile.Edge).ToList())
                _profiles[other.Address] = other.Unplaced();
        _profiles[profile.Address] = profile;
    }

    private bool CheckJoins()
    {
        var joined = _profiles.Values.Where(profile => profile.Join is not null).ToList();
        var wrong = joined.Where(network => _profiles.GetValueOrDefault(network.Join!.With)?.MayJoin(network) != true
            || joined.Count(other => other.Join!.With == network.Join.With) > 1).ToList();
        foreach (var network in wrong) _profiles[network.Address] = network with { Join = null };
        foreach (var network in joined.Except(wrong))
            foreach (var part in KnownDevice.Of(network, _profiles).WithOnePosition().Parts) _profiles[part.Address] = part;
        return wrong.Count == 0;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        var saved = Load(_path);
        lock (_gate)
        {
            foreach (var profile in saved) _profiles[profile.Address] = profile;
            if (!CheckJoins()) KeepCopy(_path);
        }
        _loaded = true;
    }

    private List<DeviceProfile> Load(string path)
    {
        try
        {
            var saved = JsonSerializer.Deserialize<List<JsonElement>>(File.ReadAllText(path)) ?? [];
            var valid = saved.Select(Read).OfType<DeviceProfile>().Where(profile => profile.IsValid)
                .DistinctBy(profile => profile.Address).ToList();
            if (valid.Count < saved.Count || valid.Any(profile => profile.HasWrongWakeAddresses)) KeepCopy(path);
            return valid.Select(profile => profile.WithoutWrongWakeAddresses().Limited()).ToList();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (JsonException)
        {
            KeepCopy(path);
            return [];
        }
    }

    private static DeviceProfile? Read(JsonElement entry)
    {
        try
        {
            return entry.Deserialize<DeviceProfile>(Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void KeepCopy(string path)
    {
        File.Copy(path, path + ".bad", overwrite: true);
        _damaged = true;
    }
}
