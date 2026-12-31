using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public enum AutomationCommandKind { Switch, Add, Turn, Remove }

public sealed record AutomationCommand(AutomationCommandKind Kind, bool Enabled = false, int Number = 0,
    AutomationEvent When = default, string? Device = null, AutomationAction Do = default)
{
    public static AutomationCommand? Parse(string json) => Read(json) switch
    {
        { Action: "automations", Enabled: { } enabled } => new(AutomationCommandKind.Switch, enabled),
        { Action: "addAutomation", When: { } when, Do: { } action } add when ValueOf<AutomationEvent>(when) is { } what && ValueOf<AutomationAction>(action) is { } then =>
            new(AutomationCommandKind.Add, When: what, Device: add.Address, Do: then),
        { Action: "turnAutomation", Number: { } number, Enabled: { } enabled } => new(AutomationCommandKind.Turn, enabled, number),
        { Action: "removeAutomation", Number: { } number } => new(AutomationCommandKind.Remove, Number: number),
        _ => null
    };

    private static T? ValueOf<T>(string name) where T : struct, Enum => Enum.GetNames<T>().Contains(name) ? Enum.Parse<T>(name) : null;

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

    private sealed record Message(string? Action, bool? Enabled, int? Number, string? Address, string? When, string? Do);
}
