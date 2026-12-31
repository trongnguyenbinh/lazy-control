using System.IO;
using System.Security;
using System.Text.Json;
using System.ComponentModel;
using System.Windows.Threading;
using LazyControl.Core;

namespace LazyControl;

public enum WindowCommand { Minimize, Maximize, Close }

public sealed class UiBridge : IDisposable
{
    private const string Ready = "ready";
    private const string Startup = "startup";
    private const string Language = "language";
    private const string Theme = "theme";
    private const string FoldGroup = "foldGroup";
    private const string ReturnLocal = "returnLocal";
    private const string StopControl = "stopControl";
    private const string Control = "control";
    private const string Calibrate = "calibrate";
    private const string Hit = "hit";
    private const string CancelCalibration = "cancelCalibration";
    private const string ZoomIn = "zoomIn";
    private const string ZoomOut = "zoomOut";
    private const string ZoomReset = "zoomReset";
    private const string Minimize = "minimize";
    private const string Maximize = "maximize";
    private const string Close = "close";
    private const string OtherPcs = "otherPcs";
    private const string SharedClipboard = "sharedClipboard";
    private const string PairingPage = "pairingPage";
    private const string Pair = "pair";
    private const string PairSame = "pairSame";
    private const string PairCancel = "pairCancel";
    private const string AllowFirewall = "allowFirewall";
    private const string Files = "files";
    private const string SendFiles = "sendFiles";
    private const string ChooseFiles = "chooseFiles";
    private const string ChooseFolders = "chooseFolders";
    private const string PauseFiles = "pauseFiles";
    private const string CancelFiles = "cancelFiles";
    private const string RemoveFiles = "removeFiles";
    private const string SendWaiting = "sendWaiting";
    private const string DropWaiting = "dropWaiting";
    private const string FetchFiles = "fetchFiles";
    private const string UnshelveFiles = "unshelveFiles";
    private const string ManagePcs = "managePcs";
    private const string Wake = "wake";
    private const string OpenFolder = "openFolder";
    private const string ChangeFolder = "changeFolder";
    private const string ShowFiles = """{"type":"showFiles"}""";
    private const int CalibrationClosed = 0;
    private const int FullVolume = 100;
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan CableInterval = TimeSpan.FromSeconds(3);
    private readonly AppHost _host;
    private readonly DeviceCommands _commands;
    private readonly Action<string> _post;
    private readonly Action<int> _zoom;
    private readonly Action<WindowCommand> _window;
    private readonly ClipboardPage _clipboard;
    private readonly SharePage _share;
    private readonly ActivityPage _activity;
    private readonly NoticePage _notices;
    private readonly PhotosPage _photos;
    private readonly DispatcherTimer _progress = new() { Interval = ProgressInterval };
    private readonly DispatcherTimer _cable = new() { Interval = CableInterval };
    private CancellationTokenSource? _calibration;
    private TaskCompletionSource _hit = new();
    private string? _sent;
    private string? _sentFiles;
    private string? _sentManaged;
    private bool _isReady;
    private bool _disposed;

    public UiBridge(AppHost host, Action<string> post, Action<int> zoom, Action<WindowCommand> window)
    {
        _host = host;
        _post = post;
        _zoom = zoom;
        _window = window;
        _commands = new DeviceCommands(host.Profiles, () => host.Layout,
            address => host.Devices.FirstOrDefault(device => device.Address == address)?.Name, () => host.Pcs.Remote.IsGuarded);
        _clipboard = new(host.Clipboard.History, () => host.Clipboard.IsKept, host.Clipboard.SetKept, host.Clipboard.Copy, PicturePreview.Of,
            json => _progress.Dispatcher.BeginInvoke(() => Post(json)));
        _share = new(host.Share, FileDialogs.ChooseFiles, action => Later(action), Post);
        _activity = new(host.Activity, host.ActivityDevices, action => Later(action), Post);
        _notices = new(host.Notices, address => host.Profiles.DeviceOf(address)?.Name, action => Later(action), Post, TimeProvider.System);
        _photos = new(host.Pcs.Looks, host.Pcs.SetShowsPhotos, PairedPhones, action => Later(action), Post, TimeProvider.System);
        host.Changed += SendChanges;
        host.Changed += _photos.Refresh;
        host.FilesChanged += SendFileChanges;
        host.ManagedChanged += SendManagedChanges;
        _progress.Tick += (_, _) => SendFileChanges();
        _cable.Tick += (_, _) => CheckCable();
    }

    public void Receive(string json, IReadOnlyList<string> dropped)
    {
        var kept = ClipboardCommand.Parse(json);
        if (UiCommand.Parse(json) is not { } command) return;
        try
        {
            if (kept is not null) _clipboard.Handle(kept);
            else if (ShareCommand.Parse(json) is { } share) _share.Handle(share);
            else if (ActivityCommand.Parse(json) is { } activity) _activity.Handle(activity);
            else if (NoticeCommand.Parse(json) is { } notice) _notices.Handle(notice);
            else if (PhotosCommand.Parse(json) is { } photos) _photos.Handle(photos);
            else if (AutomationCommand.Parse(json) is { } automation) Handle(automation);
            else if (command.Action == SendFiles) Send(command.Address, dropped);
            else Handle(command);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            _host.Report(new(MessageId.PreferenceFailed, error.Message));
            SendState();
        }
    }

    private void Handle(AutomationCommand command)
    {
        switch (command.Kind)
        {
            case AutomationCommandKind.Switch:
                _host.SetAutomations(command.Enabled);
                break;
            case AutomationCommandKind.Add:
                var isAdded = _host.Automations.Add(command.When, command.Device, command.Do);
                Post(JsonSerializer.Serialize(new { type = "automationAdded", isAdded }, UiJson.Options));
                break;
            case AutomationCommandKind.Turn:
                _host.Automations.SetRule(command.Number, command.Enabled);
                break;
            case AutomationCommandKind.Remove:
                _host.Automations.Remove(command.Number);
                break;
        }
    }

    private void Handle(UiCommand command)
    {
        switch (command.Action)
        {
            case Ready:
                _isReady = true;
                _cable.Start();
                CheckCable();
                SendState();
                break;
            case Startup when command.Enabled is { } enabled:
                _host.StartsWithWindows = enabled;
                SendState();
                break;
            case Language when command.Language is { } language:
                _host.SetLanguage(language);
                break;
            case Theme when command.Theme is { } theme:
                _host.SetTheme(theme);
                break;
            case FoldGroup when command is { Group: { } group, Enabled: { } isFolded }:
                _host.FoldGroup(group, isFolded);
                break;
            case ReturnLocal:
                _host.ReturnLocal();
                break;
            case StopControl when command.Address is { } address:
                _host.StopPhone(address);
                break;
            case Control when command.Address is { } address && _host.Profiles.For(address) is { IsPhone: true, Approved: true }:
                _host.Controller.Enter(address);
                break;
            case Calibrate when command.Address is { } address:
                _ = CalibrateAsync(address);
                break;
            case Hit:
                _hit.TrySetResult();
                break;
            case CancelCalibration:
                _calibration?.Cancel();
                break;
            case ZoomIn:
                _zoom(1);
                break;
            case ZoomOut:
                _zoom(-1);
                break;
            case ZoomReset:
                _zoom(0);
                break;
            case Minimize:
                _window(WindowCommand.Minimize);
                break;
            case Maximize:
                _window(WindowCommand.Maximize);
                break;
            case Close:
                _window(WindowCommand.Close);
                break;
            case OtherPcs when command.Enabled is { } enabled:
                _host.Pcs.SetOn(enabled);
                break;
            case SharedClipboard when command.Enabled is { } enabled:
                _host.Clipboard.SetShared(enabled);
                break;
            case Files when command.Enabled is { } enabled:
                _host.Pcs.SetSharesFiles(enabled);
                break;
            case ManagePcs when command.Enabled is { } enabled:
                _host.Pcs.SetManages(enabled);
                break;
            case ChooseFiles:
                Later(() => Send(command.Address, FileDialogs.ChooseFiles()));
                break;
            case ChooseFolders:
                Later(() => Send(command.Address, FileDialogs.ChooseFolders()));
                break;
            case PauseFiles when command is { Number: { } number, Enabled: { } enabled }:
                _host.Pcs.Files.Pause(number, enabled);
                break;
            case CancelFiles when command.Number is { } number:
                _host.Pcs.Files.Cancel(number);
                break;
            case RemoveFiles when command.Number is { } number:
                _host.Pcs.Files.Remove(number);
                break;
            case SendWaiting when command.Address is { } address:
                _host.SendWaiting(address);
                break;
            case DropWaiting:
                _host.SendWaiting(null);
                break;
            case FetchFiles when command.Number is { } number:
                _host.Pcs.Files.Fetch(number);
                break;
            case UnshelveFiles when command.Number is { } number:
                _host.Pcs.Files.Unshelve(number);
                break;
            case OpenFolder:
                Later(() => FileDialogs.Open(command.Number is { } opened && _host.Pcs.Files.FolderOf(opened) is { } folder
                    ? folder : _host.Pcs.ReceivingFolder), MessageId.FolderFailed);
                break;
            case ChangeFolder:
                Later(() =>
                {
                    if (FileDialogs.ChooseFolder(_host.Pcs.ReceivingFolder) is { } folder) _host.Pcs.SetReceivingFolder(folder);
                });
                break;
            case PairingPage when command.Enabled is { } enabled:
                _host.Pcs.SetPairingOpen(enabled);
                break;
            case Pair:
                _ = _host.Pcs.PairAsync(command.Address, command.Host);
                break;
            case PairSame when command.Digits is { } digits:
                _host.Pcs.ConfirmPairing(digits);
                break;
            case PairCancel:
                _host.Pcs.CancelPairing();
                break;
            case AllowFirewall:
                _ = AllowFirewallAsync();
                break;
            case Wake when command is { Address: { } address, Value: null } && IsPairedPc(address):
                _host.Pcs.Manager.Wake(address);
                break;
            case not null when command.Address is { } address && ManageActionOf(command) is { } action && IsPairedPc(address):
                _host.Pcs.Manager.Send(address, action, command.Value);
                break;
            case not null when _host.Mouse.Apply(command):
                break;
            default:
                _ = ApplyAsync(command);
                break;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _progress.Stop();
        _cable.Stop();
        _clipboard.Dispose();
        _share.Dispose();
        _activity.Dispose();
        _notices.Dispose();
        _host.Changed -= _photos.Refresh;
        _photos.Dispose();
        _host.Changed -= SendChanges;
        _host.FilesChanged -= SendFileChanges;
        _host.ManagedChanged -= SendManagedChanges;
        _host.Pcs.SetPairingOpen(false);
        _host.Pcs.CancelPairing();
        _calibration?.Cancel();
    }

    public void SetMinimized(bool isMinimized) => _photos.SetMinimized(isMinimized);

    private IReadOnlyList<RemoteDevice> PairedPhones() => [.. _host.Profiles.All().Where(profile => profile is { IsPhone: true, Approved: true })
        .Select(profile => new RemoteDevice(profile.Address, _host.Profiles.DeviceOf(profile.Address)?.Name ?? profile.Name))];

    private static ManageAction? ManageActionOf(UiCommand command) => ManageCommand.ActionOf(command.Action ?? "") switch
    {
        ManageAction.Volume when command.Value is >= 0 and <= FullVolume => ManageAction.Volume,
        (ManageAction.Mute or ManageAction.Unmute or ManageAction.Lock or ManageAction.Sleep or ManageAction.Ring or ManageAction.StopRing
            or ManageAction.Restart or ManageAction.ShutDown or ManageAction.Cancel)
            and var action when command.Value is null => action,
        _ => null
    };

    private bool IsPairedPc(string address) => _host.Profiles.For(address) is { IsPc: true, Approved: true };

    private void Send(string? address, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        if (address is null && !_host.Pcs.Files.Shelve(paths)) _host.Report(new(_host.Pcs.Files.IsOn ? MessageId.ShelfFull : MessageId.FilesNotSent));
        if (address is not null && !_host.Pcs.Files.Send(address, paths)) _host.Report(new(MessageId.FilesNotSent));
    }

    private void Later(Action action, MessageId failure = MessageId.PreferenceFailed) => _progress.Dispatcher.BeginInvoke(() =>
    {
        try
        {
            if (!_disposed) action();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or Win32Exception)
        {
            _host.Report(new(failure, error.Message));
        }
    });

    private async Task ApplyAsync(UiCommand command)
    {
        var applied = false;
        await _host.SaveAsync(() => applied = _commands.Apply(command));
        if (!applied && DeviceCommands.GivesRight(command) && _host.Pcs.Remote.IsGuarded) _host.RefuseWhileControlled();
        if (!applied) SendState();
        else if (command is { Address: { } address, Edge: not null }) _host.Pcs.TellPosition(address);
    }

    private async Task AllowFirewallAsync()
    {
        if (await Firewall.AskAsync() is { } allowed)
            _host.Report(new(allowed ? MessageId.FirewallAllowed : MessageId.FirewallFailed));
    }

    private async Task CalibrateAsync(string address)
    {
        if (_calibration is not null || _host.Profiles.DeviceOf(address) is not { Bluetooth: { Approved: true } bluetooth } device || bluetooth.Address != address) return;
        using var cancel = new CancellationTokenSource();
        _calibration = cancel;
        var step = CalibrationClosed;
        try
        {
            await _host.CalibrateAsync(address, NextHit, cancel.Token);
        }
        finally
        {
            _calibration = null;
            SendCalibration(CalibrationClosed, device.Name);
        }

        Task NextHit()
        {
            _hit = new TaskCompletionSource();
            SendCalibration(++step, device.Name);
            return _hit.Task;
        }
    }

    private void SendCalibration(int step, string name) =>
        Post(JsonSerializer.Serialize(new { type = "calibration", step, name }, UiJson.Options));

    private void CheckCable() => _ = Task.Run(_host.Cable.Check);

    private void SendState()
    {
        _sent = null;
        _sentFiles = null;
        _sentManaged = null;
        SendChanges();
        _share.Show();
    }

    private void SendChanges()
    {
        PostNew(JsonSerializer.Serialize(UiState.From(_host), UiJson.Options), ref _sent);
        SendFileChanges();
        SendManagedChanges();
        if (_isReady && _host.Notices.TakeRequest() is { } asked)
            Post(JsonSerializer.Serialize(new { type = "showNotice", address = asked.Address, id = asked.Id }, UiJson.Options));
    }

    private void SendManagedChanges() => PostNew(JsonSerializer.Serialize(UiManaged.From(_host), UiJson.Options), ref _sentManaged);

    private void SendFileChanges()
    {
        var files = UiFiles.From(_host);
        _progress.IsEnabled = !_disposed && files.Exchanges.Any(exchange => !exchange.IsEnded);
        PostNew(JsonSerializer.Serialize(files, UiJson.Options), ref _sentFiles);
        if (!_isReady || !_host.IsFilesRequested) return;
        _host.FilesShown();
        Post(ShowFiles);
    }

    private void PostNew(string json, ref string? sent)
    {
        if (json == sent) return;
        sent = json;
        Post(json);
    }

    private void Post(string json)
    {
        if (!_disposed) _post(json);
    }
}
