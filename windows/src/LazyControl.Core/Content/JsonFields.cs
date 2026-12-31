using System.Text.Json;

namespace LazyControl.Core;

internal readonly struct JsonFields
{
    private const int TokenLength = 32;
    private readonly JsonElement _fields;

    private JsonFields(JsonElement fields) => _fields = fields;

    public static JsonFields Of(byte[] content) => Of(PcJson.Read<JsonElement>(content));

    public static JsonFields Of(JsonElement fields) => fields.ValueKind == JsonValueKind.Object && HasReadableNames(fields) ? new(fields) : throw Invalid();

    public static InvalidDataException Invalid() => new("The message about the content of a phone is not valid.");

    public static bool IsToken(string text) => text.Length == TokenLength && text.All(char.IsAsciiHexDigitLower);

    public static string NameOf<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName($"{value}");

    public static T? ValueOf<T>(string? name) where T : struct, Enum =>
        Enum.GetValues<T>().Where(value => NameOf(value) == name).Select(value => (T?)value).FirstOrDefault();

    public bool Has(string name) => _fields.TryGetProperty(name, out _);

    public string Text(string name) => TextOf(Field(name));

    public string Text(string name, int maxLength) => Text(name) is { Length: > 0 } text && text.Length <= maxLength ? text : throw Invalid();

    public string? TextIfThere(string name) => Has(name) ? Text(name) : null;

    public string? TextOrNothing(string name) => Has(name) && Field(name).ValueKind == JsonValueKind.String ? Text(name) : null;

    public string? TokenIfThere(string name) => Has(name) ? Text(name) is var text && IsToken(text) ? text : throw Invalid() : null;

    public bool Flag(string name) => Has(name) && Field(name).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Invalid()
    };

    public long Number(string name, long least, long most) => NumberOf(Field(name), least, most);

    public long? NumberIfThere(string name, long least, long most) => Has(name) ? Number(name, least, most) : null;

    public int Request() => (int)Number("request", 1, int.MaxValue);

    public IReadOnlyList<JsonElement> List(string name) =>
        Field(name) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray().ToList() : throw Invalid();

    public static string TextOf(JsonElement field)
    {
        try
        {
            return field.ValueKind == JsonValueKind.String ? field.GetString()! : throw Invalid();
        }
        catch (InvalidOperationException)
        {
            throw Invalid();
        }
    }

    public static long NumberOf(JsonElement field, long least, long most) =>
        field.ValueKind == JsonValueKind.Number && field.TryGetInt64(out var number) && number >= least && number <= most ? number : throw Invalid();

    private JsonElement Field(string name) => _fields.TryGetProperty(name, out var field) ? field : throw Invalid();

    internal static bool HasReadableNames(JsonElement fields)
    {
        try
        {
            return fields.EnumerateObject().All(field => field.Name is not null);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
