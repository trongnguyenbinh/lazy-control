using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public sealed record UiNotice(string Number, int Id, string Address, string Device, bool IsCurrent, string App, string? Title, string? Text, long Time, bool Reply,
    string? Icon, NoticeState State)
{
    public override string ToString() => $"Notice {Id}";
}

public sealed record UiPlayer(string Address, string Device, bool IsCurrent, bool IsStopped, bool IsPlaying, string App, int Track, string? Title, string? Artist,
    int? Position, int? Length, int Speed, IReadOnlyList<PlayerAction> Can, string? Cover)
{
    public override string ToString() => nameof(UiPlayer);
}

public sealed record UiHiddenApp(string Number, string Name, bool IsHidden);

public sealed record UiRuledApp(string Number, string Name, ShowRule Rule);

public sealed record UiNotices(IReadOnlyList<UiNotice> Entries, IReadOnlyList<UiPlayer> Players, IReadOnlyList<UiHiddenApp> OwnApps,
    IReadOnlyList<UiRuledApp> Apps, bool IsDamaged)
{
    public string Type => "notices";
}

public sealed class NoticePage : IDisposable
{
    private static readonly TimeSpan ChangeInterval = TimeSpan.FromMilliseconds(250);
    private readonly NoticeCenter _center;
    private readonly Func<string, string?> _nameOf;
    private readonly Action<Action> _onWindow;
    private readonly Action<string> _post;
    private readonly Throttle _changes;
    private readonly HashSet<(string Address, string Name)> _pictures = [];
    private volatile bool _isOpen;

    public NoticePage(NoticeCenter center, Func<string, string?> nameOf, Action<Action> onWindow, Action<string> post, TimeProvider clock)
    {
        _center = center;
        _nameOf = nameOf;
        _onWindow = onWindow;
        _post = post;
        _changes = new(ChangeInterval, clock, () => _onWindow(Show));
        center.Sharing.Changed += Refresh;
        center.Sharing.In.Replied += TellReply;
    }

    public void Handle(NoticeCommand command)
    {
        switch (command.Kind)
        {
            case NoticeCommandKind.Open:
                _isOpen = command.Enabled;
                _pictures.Clear();
                if (!_isOpen) break;
                Show();
                break;
            case NoticeCommandKind.See:
                _center.See();
                break;
            case NoticeCommandKind.Share:
                _center.SetShared(command.Enabled);
                break;
            case NoticeCommandKind.ShowPlayers:
                _center.SetShowsPlayers(command.Enabled);
                break;
            case NoticeCommandKind.Quiet:
                _center.SetQuiet(command.Enabled);
                break;
            case NoticeCommandKind.AskAccess:
                _ = _center.AskAccessAsync();
                break;
            case NoticeCommandKind.Dismiss:
                In.Dismiss(command.Address, command.Number);
                break;
            case NoticeCommandKind.Reply:
                if (!In.Reply(command.Address, command.Number, command.Text)) TellReply(command.Address, command.Number, NoticeState.NotPossible);
                break;
            case NoticeCommandKind.Clear:
                In.Clear();
                break;
            case NoticeCommandKind.HideApp:
                if (OwnApps.FirstOrDefault(app => app.Id == command.App) is { } own) Rules.SetHidden(own.Id, own.Name, command.Enabled);
                break;
            case NoticeCommandKind.RuleApp:
                if (Apps.FirstOrDefault(app => app.Id == command.App) is { } ruled) Rules.SetRule(ruled.Id, ruled.Name, command.Rule);
                break;
            case NoticeCommandKind.ResetRules:
                Rules.Reset();
                break;
            case NoticeCommandKind.Play:
                _center.Sharing.PlayersIn.Act(command.Address, command.Player, command.Track, command.Position);
                break;
            case NoticeCommandKind.ShowAgain:
                _center.Sharing.PlayersIn.AskAgain(command.Address);
                break;
        }
    }

    public void Dispose()
    {
        _isOpen = false;
        _center.Sharing.Changed -= Refresh;
        _center.Sharing.In.Replied -= TellReply;
        _changes.Dispose();
    }

    private NoticesIn In => _center.Sharing.In;
    private NoticeRules Rules => _center.Sharing.Rules;
    private IReadOnlyList<NoticeApp> OwnApps => _center.Sharing.Out.Apps.With(Rules.Hidden);
    private IReadOnlyList<NoticeApp> Apps => In.Apps.With(Rules.Ruled);

    private void Refresh()
    {
        if (_isOpen) _changes.Raise();
    }

    private void Show()
    {
        if (!_isOpen) return;
        var view = View();
        Post(view);
        foreach (var notice in view.Entries) ShowPicture(notice.Address, notice.Icon);
        foreach (var player in view.Players) ShowPicture(player.Address, player.Cover);
    }

    private UiNotices View() => new(
        [.. In.Devices.SelectMany(device => device.Entries.Select(entry => From(device, entry))).OrderByDescending(notice => notice.Time)],
        [.. _center.Sharing.PlayersIn.Devices.Select(From)],
        [.. OwnApps.Select(app => new UiHiddenApp(app.Id, app.Name, Rules.Hidden.Any(hidden => hidden.Id == app.Id)))],
        [.. Apps.Select(app => new UiRuledApp(app.Id, app.Name, Rules.RuleFor(app.Id)))],
        Rules.IsDamaged);

    private UiNotice From(DeviceNotices device, NoticeEntry entry) => new($"{device.Address}/{entry.Notice.Id}", entry.Notice.Id, device.Address,
        _nameOf(device.Address) ?? "", device.IsCurrent, entry.Notice.App, entry.Notice.Title, entry.Notice.Text, entry.Notice.Time, entry.Notice.Reply,
        entry.Notice.Icon, entry.State);

    private UiPlayer From(DevicePlayer player) => new(player.Address, _nameOf(player.Address) ?? "", player.IsCurrent, player.IsStopped,
        player.State.State == PlayerState.Playing, player.State.App, player.State.Track, player.State.Title, player.State.Artist, player.Position,
        player.State.Length, player.State.Speed, player.State.Can, player.State.Cover);

    private void ShowPicture(string address, string? name)
    {
        if (name is null || _pictures.Contains((address, name)) || _center.Sharing.PictureOf(address, name) is not { } png) return;
        _pictures.Add((address, name));
        Post(new { type = "noticePicture", address, name, data = $"data:image/png;base64,{Convert.ToBase64String(png)}" });
    }

    private void TellReply(string address, int id, NoticeState state) => _onWindow(() => Post(new { type = "noticeReplied", address, id, state }));

    private void Post(object message)
    {
        if (_isOpen) _post(JsonSerializer.Serialize(message, UiJson.Options));
    }
}
