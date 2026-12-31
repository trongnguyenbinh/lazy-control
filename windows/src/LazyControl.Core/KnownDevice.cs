using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public enum DeviceWay { Automatic, Bluetooth, Network }

public sealed record DeviceJoin(string With, DeviceWay Way = DeviceWay.Automatic);

public sealed record KnownDevice(DeviceProfile? Bluetooth, DeviceProfile? Network)
{
    private DeviceProfile Main => Network ?? Bluetooth!;

    public string Address => Main.Address;
    public string Name => Main.Name;
    public bool HasName => !Parts.Any(part => part.IsAddress(Name));
    public bool IsApproved => Parts.Any(part => part.Approved);
    public bool IsJoined => Bluetooth is not null && Network is not null;
    public DeviceWay Way => Network?.Join?.Way ?? DeviceWay.Automatic;
    public IReadOnlyList<DeviceProfile> Parts => [.. new[] { Bluetooth, Network }.OfType<DeviceProfile>()];

    public bool Has(string? address) => address is not null && (Bluetooth?.Address == address || Network?.Address == address);

    public bool IsConnected(Func<string, bool> isConnected) => Parts.Any(part => isConnected(part.Address));

    public bool IsAway(bool isNetworkOn, Func<string, bool> isConnected) => !IsConnected(isConnected) && (isNetworkOn || Bluetooth is not null);

    public DeviceProfile? Part(string address) => address == Address ? Main
        : address == Bluetooth?.Address ? Bluetooth with { Name = Main.Name, Monitor = Main.Monitor, Edge = Main.Edge }
        : null;

    public DeviceProfile PartToEnter(Func<string, bool> isConnected, Func<string, bool> isReady) =>
        IsJoined && Way == DeviceWay.Automatic && isConnected(Bluetooth!.Address) && !isReady(Network!.Address)
            ? Part(Bluetooth.Address)!
            : PartAtEdge(isConnected);

    public DeviceProfile? MissingWay(Func<string, bool> isConnected)
    {
        if (!IsJoined || Way == DeviceWay.Automatic) return null;
        var (chosen, other) = Way == DeviceWay.Bluetooth ? (Bluetooth!, Network!) : (Network!, Bluetooth!);
        return !isConnected(chosen.Address) && isConnected(other.Address) ? Part(chosen.Address) : null;
    }

    public DeviceProfile PartAtEdge(Func<string, bool> isConnected) => IsJoined && UsesBluetooth(isConnected) ? Part(Bluetooth!.Address)! : Main;

    public static KnownDevice Of(DeviceProfile profile, IReadOnlyDictionary<string, DeviceProfile> profiles) => profile.IsPc
        ? new(profile.Join is { } join ? profiles[join.With] : null, profile)
        : new(profile, profiles.Values.FirstOrDefault(network => network.Join?.With == profile.Address));

    public static KnownDevice? Join(DeviceProfile one, DeviceProfile other)
    {
        var (bluetooth, network) = one.IsPc ? (other, one) : (one, other);
        return bluetooth.MayJoin(network) ? new KnownDevice(bluetooth, network with { Join = new(bluetooth.Address) }).WithOnePosition() : null;
    }

    public KnownDevice WithOnePosition() => Bluetooth is not { Edge: not null } || Network is null ? this
        : new(Bluetooth.Unplaced(), Network.Edge is null ? Network with { Monitor = Bluetooth.Monitor, Edge = Bluetooth.Edge } : Network);

    public IReadOnlyList<DeviceProfile> Removed() => IsJoined ? [Bluetooth!.Revoked().Calibrated(0, 0), Network!.Revoked()] : [Main.Revoked()];

    private bool UsesBluetooth(Func<string, bool> isConnected) => Way switch
    {
        DeviceWay.Bluetooth => true,
        DeviceWay.Network => false,
        _ => Bluetooth!.IsCalibrated && isConnected(Bluetooth.Address)
    };
}

public sealed class DeviceJoinConverter : JsonConverter<DeviceJoin>
{
    private static readonly DeviceJoin Unreadable = new("");

    public override DeviceJoin Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var saved = JsonElement.ParseValue(ref reader);
        return TextOf(saved, nameof(DeviceJoin.With)) is { } with && TextOf(saved, nameof(DeviceJoin.Way)) is { } name
            && Enum.GetNames<DeviceWay>().Contains(name) ? new(with, Enum.Parse<DeviceWay>(name)) : Unreadable;
    }

    public override void Write(Utf8JsonWriter writer, DeviceJoin value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString(nameof(DeviceJoin.With), value.With);
        writer.WriteString(nameof(DeviceJoin.Way), value.Way.ToString());
        writer.WriteEndObject();
    }

    private static string? TextOf(JsonElement saved, string name)
    {
        if (saved.ValueKind != JsonValueKind.Object || !saved.TryGetProperty(name, out var text) || text.ValueKind != JsonValueKind.String) return null;
        try
        {
            return text.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
