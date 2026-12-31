using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public enum ShareAction { Files, Text, Choose, Stop }

public sealed record ShareCommand(ShareAction Action, string Text = "")
{
    public static ShareCommand? Parse(string json) => Read(json) switch
    {
        { Action: "shareFiles" } => new(ShareAction.Files),
        { Action: "shareText", Text: { } text } => new(ShareAction.Text, text),
        { Action: "chooseNetwork", Address: { Length: > 0 } address } => new(ShareAction.Choose, address),
        { Action: "stopSharing" } => new(ShareAction.Stop),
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

    private sealed record Message(string? Action, string? Text, string? Address);
}

public sealed record UiSharedFile(string Name, long Size);

public sealed record UiShareNetwork(string Address, string Name);

public sealed record UiShareProblem(string Key, int? Limit);

public sealed record UiShare(bool IsActive, IReadOnlyList<UiSharedFile> Files, int LeftOut, int? TextLength, string? Link, IReadOnlyList<string> Code,
    string? Address, IReadOnlyList<UiShareNetwork> Networks, DateTimeOffset? EndsAt, int Running, int Finished, bool HasExpired, UiShareProblem? Problem)
{
    public string Type => "share";
    public int MaxText => QuickShare.MaxText;

    public static UiShare From(ShareView view) => new(view.Content is not null,
        view.Content?.Files.Select(file => new UiSharedFile(file.Name, file.Size)).ToList() ?? [],
        view.Content?.LeftOut ?? 0, view.Content?.Text?.Length, view.Link, view.Link is { } link ? QrCode.Encode(link).Rows : [],
        view.Address, view.Networks.Select(network => new UiShareNetwork(network.Address, network.Name)).ToList(),
        view.EndsAt, view.Running, view.Finished, view.HasExpired, view.Problem is { } problem ? new($"share.problem.{problem}", LimitOf(problem)) : null);

    public override string ToString() => nameof(UiShare);

    private static int? LimitOf(ShareProblem problem) => problem switch
    {
        ShareProblem.TooManyFiles => QuickShare.MaxFiles,
        ShareProblem.TextTooLong => QuickShare.MaxText,
        _ => null
    };
}

public sealed class SharePage : IDisposable
{
    private readonly QuickShare _share;
    private readonly Func<IReadOnlyList<string>> _chooseFiles;
    private readonly Action<Action> _onWindow;
    private readonly Action<string> _post;
    private string? _sent;

    public SharePage(QuickShare share, Func<IReadOnlyList<string>> chooseFiles, Action<Action> onWindow, Action<string> post)
    {
        _share = share;
        _chooseFiles = chooseFiles;
        _onWindow = onWindow;
        _post = post;
        share.Changed += Refresh;
    }

    public void Handle(ShareCommand command)
    {
        switch (command.Action)
        {
            case ShareAction.Files:
                _onWindow(ChooseFiles);
                break;
            case ShareAction.Text:
                _ = Task.Run(() => _share.ShareText(command.Text));
                break;
            case ShareAction.Choose:
                _ = Task.Run(() => _share.Choose(command.Text));
                break;
            case ShareAction.Stop:
                _share.Stop();
                break;
        }
    }

    public void Show()
    {
        _sent = null;
        Post();
    }

    public void Dispose() => _share.Changed -= Refresh;

    private void ChooseFiles()
    {
        var paths = _chooseFiles();
        if (paths.Count > 0) _ = Task.Run(() => _share.ShareFiles(paths));
    }

    private void Refresh() => _onWindow(Post);

    private void Post()
    {
        var json = JsonSerializer.Serialize(UiShare.From(_share.View), UiJson.Options);
        if (json == _sent) return;
        _sent = json;
        _post(json);
    }
}
