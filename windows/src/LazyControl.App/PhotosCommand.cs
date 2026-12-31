using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public enum PhotosCommandKind { Open, Switch, Choose, Retry }

public sealed record PhotosCommand(PhotosCommandKind Kind, bool Enabled = false, string Address = "")
{
    public static PhotosCommand? Parse(string json) => Read(json) switch
    {
        { Action: "photosPage", Enabled: { } enabled } => new(PhotosCommandKind.Open, enabled),
        { Action: "phonePhotos", Enabled: { } enabled } => new(PhotosCommandKind.Switch, enabled),
        { Action: "photosPhone", Address: { } address } => new(PhotosCommandKind.Choose, Address: address),
        { Action: "retryPhotos" } => new(PhotosCommandKind.Retry),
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

    private sealed record Message(string? Action, bool? Enabled, string? Address);
}
