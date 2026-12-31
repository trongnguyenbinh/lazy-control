using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public enum NoticeCommandKind { Open, See, Share, ShowPlayers, Quiet, AskAccess, Dismiss, Reply, Clear, HideApp, RuleApp, ResetRules, Play, ShowAgain }

public sealed record NoticeCommand(NoticeCommandKind Kind, bool Enabled = false, string Address = "", int Number = 0, string Text = "", string App = "",
    ShowRule Rule = ShowRule.Show, PlayerAction Player = PlayerAction.Play, int? Track = null, int? Position = null)
{
    public static NoticeCommand? Parse(string json) => Read(json) switch
    {
        { Action: "noticesPage", Enabled: { } enabled } => new(NoticeCommandKind.Open, enabled),
        { Action: "seeNotices" } => new(NoticeCommandKind.See),
        { Action: "sharedNotices", Enabled: { } enabled } => new(NoticeCommandKind.Share, enabled),
        { Action: "shownPlayers", Enabled: { } enabled } => new(NoticeCommandKind.ShowPlayers, enabled),
        { Action: "quietNotices", Enabled: { } enabled } => new(NoticeCommandKind.Quiet, enabled),
        { Action: "allowNotices" } => new(NoticeCommandKind.AskAccess),
        { Action: "dismissNotice", Address: { } address, Number: { } number } => new(NoticeCommandKind.Dismiss, Address: address, Number: number),
        { Action: "replyNotice", Address: { } address, Number: { } number, Text: { } text } =>
            new(NoticeCommandKind.Reply, Address: address, Number: number, Text: text),
        { Action: "clearNotices" } => new(NoticeCommandKind.Clear),
        { Action: "hideApp", App: { } app, Enabled: { } enabled } => new(NoticeCommandKind.HideApp, enabled, App: app),
        { Action: "ruleApp", App: { } app, Rule: { } rule } when Enum.GetNames<ShowRule>().Contains(rule) =>
            new(NoticeCommandKind.RuleApp, App: app, Rule: Enum.Parse<ShowRule>(rule)),
        { Action: "resetRules" } => new(NoticeCommandKind.ResetRules),
        { Action: "player", Address: { } address, Name: { } name } player when Enum.GetNames<PlayerAction>().Contains(name) =>
            new(NoticeCommandKind.Play, Address: address, Player: Enum.Parse<PlayerAction>(name), Track: player.Track, Position: player.Position),
        { Action: "showPlayer", Address: { } address } => new(NoticeCommandKind.ShowAgain, Address: address),
        _ => null
    };

    public override string ToString() => $"{Kind}";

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

    private sealed record Message(string? Action, bool? Enabled, string? Address, int? Number, string? Text, string? App, string? Rule, string? Name, int? Track, int? Position)
    {
        public override string ToString() => nameof(Message);
    }
}
