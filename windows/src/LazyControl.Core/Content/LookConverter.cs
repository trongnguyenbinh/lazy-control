using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public sealed class LookConverter : JsonConverter<int?>
{
    public override int? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonElement.ParseValue(ref reader) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var look) ? look : null;

    public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options)
    {
        if (value is { } look) writer.WriteNumberValue(look);
        else writer.WriteNullValue();
    }
}
