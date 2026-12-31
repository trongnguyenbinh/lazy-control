using System.Text.Json;
using LazyControl.Core;

namespace LazyControl;

public sealed record UiPhotos(IReadOnlyList<RemoteDevice> Phones, string? Chosen, string Device, string Status, bool CanRetry)
{
    public string Type => "photos";

    public override string ToString() => Status;
}

public sealed class PhotosPage : IDisposable
{
    private const string NoPhone = "NoPhone";
    private static readonly TimeSpan ChangeInterval = TimeSpan.FromMilliseconds(250);
    private readonly ContentLooks _looks;
    private readonly Action<bool> _setOn;
    private readonly Func<IReadOnlyList<RemoteDevice>> _phones;
    private readonly Action<string> _post;
    private readonly Throttle _changes;
    private string? _chosen;
    private bool _isChosenByUser;
    private string? _sent;
    private bool _isOpen;
    private bool _isMinimized;

    public PhotosPage(ContentLooks looks, Action<bool> setOn, Func<IReadOnlyList<RemoteDevice>> phones, Action<Action> onWindow,
        Action<string> post, TimeProvider clock)
    {
        _looks = looks;
        _setOn = setOn;
        _phones = phones;
        _post = post;
        _changes = new(ChangeInterval, clock, () => onWindow(Refresh));
        looks.Changed += _changes.Raise;
    }

    public void Handle(PhotosCommand command)
    {
        switch (command.Kind)
        {
            case PhotosCommandKind.Open:
                _isOpen = command.Enabled;
                _sent = null;
                if (!_isChosenByUser && !IsConnected(_chosen)) _chosen = null;
                break;
            case PhotosCommandKind.Switch:
                _setOn(command.Enabled);
                break;
            case PhotosCommandKind.Choose:
                (_chosen, _isChosenByUser) = (command.Address, true);
                break;
            case PhotosCommandKind.Retry when _chosen is { } address:
                _looks.Retry(address);
                break;
        }
        Refresh();
    }

    public void SetMinimized(bool isMinimized)
    {
        _isMinimized = isMinimized;
        Refresh();
    }

    public void Refresh()
    {
        if (!_isOpen)
        {
            _looks.SetVisible(null);
            return;
        }
        var phones = _phones();
        var shown = Choose(phones);
        _looks.SetVisible(_isMinimized ? null : shown?.Address);
        var view = shown is null ? null : _looks.For(shown.Address);
        var json = JsonSerializer.Serialize(new UiPhotos(phones, shown?.Address, shown?.Name ?? "", view?.Status.ToString() ?? NoPhone, view?.CanRetry ?? false),
            UiJson.Options);
        if (json == _sent) return;
        _sent = json;
        _post(json);
    }

    public void Dispose()
    {
        _looks.Changed -= _changes.Raise;
        _changes.Dispose();
        _isOpen = false;
        _looks.SetVisible(null);
    }

    private RemoteDevice? Choose(IReadOnlyList<RemoteDevice> phones)
    {
        if (phones.All(phone => phone.Address != _chosen)) (_chosen, _isChosenByUser) = (null, false);
        _chosen ??= phones.FirstOrDefault(phone => IsConnected(phone.Address))?.Address;
        return phones.FirstOrDefault(phone => phone.Address == _chosen) ?? phones.FirstOrDefault();
    }

    private bool IsConnected(string? address) =>
        address is not null && _looks.For(address).Status is not (ContentStatus.NotConnected or ContentStatus.SwitchOff);
}
