using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public enum TerminalRecordKind { Terminal, PermissionGiven, PermissionRemoved, Stopped, AllowedAgain, Refused, Cleared }

public sealed record TerminalRecordEntry(TerminalRecordKind Kind, string? Name, DateTimeOffset Time)
{
    private const int MaxName = 64;
    private const string NoName = "?";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public DateTimeOffset? End { get; init; }
    public DateTimeOffset? Last { get; init; }
    public int? Times { get; init; }
    public long Number { get; init; }
    public string? Device { get; init; }
    public bool IsOpen { get; init; }

    public bool HasLostEnd => Kind == TerminalRecordKind.Terminal && End is null && !IsOpen;

    private DateTimeOffset LastMoment => End ?? Last ?? Time;

    public static string Named(string name) => RemoteDevice.FromReportedName(NoName, name).Name;

    public bool IsAbout(string device, string name) => Device is null ? Name == Named(name) : Device == device;

    public bool IsWithin(TimeSpan span, DateTimeOffset now) => now - Time < span;

    public bool IsOlderThan(TimeSpan span, DateTimeOffset now) => !IsOpen && now - LastMoment > span;

    public TerminalRecordEntry Repeated(DateTimeOffset now) => this with { Last = now, Times = Times + 1 };

    public string ToJson() => JsonSerializer.Serialize(new Saved(Kind, Name, Time, End, Last, Times), Options);

    public static TerminalRecordEntry? Read(JsonElement json)
    {
        try
        {
            return json.Deserialize<Saved>(Options) is { Kind: { } kind, Time: { } time } saved
                && (kind == TerminalRecordKind.Cleared || IsName(saved.Name))
                && (kind != TerminalRecordKind.Refused || saved is { Last: not null, Times: >= 1 })
                    ? new(kind, saved.Name, time) { End = saved.End, Last = saved.Last, Times = saved.Times }
                    : null;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool IsName(string? name) => name is { Length: > 0 } && RemoteDevice.Clean(name, MaxName) == name;

    private sealed record Saved(TerminalRecordKind? Kind, string? Name, DateTimeOffset? Time, DateTimeOffset? End, DateTimeOffset? Last, int? Times);
}
