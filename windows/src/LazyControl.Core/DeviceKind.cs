using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

[JsonConverter(typeof(DeviceKindConverter))]
public enum DeviceKind { Pc, Phone }

public sealed class DeviceKindConverter : JsonConverter<DeviceKind>
{
    private const string Pc = "pc";
    private const string Phone = "phone";

    public override bool HandleNull => true;

    public override DeviceKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var kind = JsonElement.ParseValue(ref reader);
        try
        {
            return kind.ValueKind == JsonValueKind.String && kind.ValueEquals(Phone) ? DeviceKind.Phone : DeviceKind.Pc;
        }
        catch (InvalidOperationException)
        {
            return DeviceKind.Pc;
        }
    }

    public override void Write(Utf8JsonWriter writer, DeviceKind value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value == DeviceKind.Phone ? Phone : Pc);
}
