using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public enum ClipboardAction { Open, Keep, Search, Copy, Remove, Clear }

public sealed record ClipboardCommand(ClipboardAction Action, bool Enabled = false, string Text = "")
{
    private const int MaxSearch = 200;

    public static ClipboardCommand? Parse(string json) => Read(json) switch
    {
        { Action: "clipboardPage", Enabled: { } enabled } => new(ClipboardAction.Open, enabled),
        { Action: "keepClipboard", Enabled: { } enabled } => new(ClipboardAction.Keep, enabled),
        { Action: "searchClipboard", Search: { Length: <= MaxSearch } search } => new(ClipboardAction.Search, Text: search),
        { Action: "copyClipboard", Id: { Length: > 0 } id } => new(ClipboardAction.Copy, Text: id),
        { Action: "removeClipboard", Id: { Length: > 0 } id } => new(ClipboardAction.Remove, Text: id),
        { Action: "clearClipboard", Id: { Length: > 0 } id } => new(ClipboardAction.Clear, Text: id),
        _ => null
    };

    public override string ToString() => $"{Action}";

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

    private sealed record Message(string? Action, bool? Enabled, string? Id, string? Search);
}
