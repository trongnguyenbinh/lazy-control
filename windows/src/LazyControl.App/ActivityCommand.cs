using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public enum ActivityAction { Open, Filter, Clear }

public sealed record ActivityCommand(ActivityAction Action, bool Enabled = false, ActivityKind? Kind = null, int? Device = null)
{
    public static ActivityCommand? Parse(string json) => Read(json) switch
    {
        { Action: "activityPage", Enabled: { } enabled } => new(ActivityAction.Open, enabled),
        { Action: "filterActivity", Kind: null } filter => new(ActivityAction.Filter, Device: filter.Device),
        { Action: "filterActivity", Kind: { } kind } filter when Enum.GetNames<ActivityKind>().Contains(kind) =>
            new(ActivityAction.Filter, Kind: Enum.Parse<ActivityKind>(kind), Device: filter.Device),
        { Action: "clearActivity" } => new(ActivityAction.Clear),
        _ => null
    };

    private static Message? Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Message>(json, UiJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Message(string? Action, bool? Enabled, string? Kind, int? Device);
}
