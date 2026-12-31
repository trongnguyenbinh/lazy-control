using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl;

public sealed class AppHost : IDisposable
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string LanguageValue = "Language";
    private const string ThemeValue = "Theme";
    private const string FoldedGroupsValue = "FoldedGroups";
    private const string AutomationsValue = "Automations";
    private const string AutomationsFile = "automations.json";
    private const int ReturnPollMs = 10;
    private const int PassingMs = 4000;
    private const int FlickCheckMs = 100;
    private const int DropWaitMs = 300;
    private const uint KeepState = 0x80000000;
    private const uint StayAwake = 0x00000001;
    private static readonly TimeSpan ReleaseLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan WindowsEndTellLimit = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan WindowsEndCloseLimit = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(3);
    private readonly Dispatcher _dispatcher;
    private readonly BlePeripheral _phones = new();
    private readonly DeviceLinks _link;
    private readonly FlickEdge _flick;
    private readonly object _timerGate = new();
    private readonly CancellationTokenSource _stop = new();
    private InputHook? _hook;
    private Task? _run;
    private CancellationTokenSource? _calibration;
    private Task _saving = Task.CompletedTask;
    private bool _fastTimer;
    private readonly DispatcherTimer _flickTimer;
    private FlickTarget? _flickShown;
    private long _dragged;
    private long _draggedAt;
    private int _dragPosted;
    private readonly HeaderStatus _status;
    private readonly ISystemPlayers _players;

    public AppHost(Dispatcher dispatcher, AppInstance instance, IInputPlayer? player = null, ISystemNotices? notices = null,
        ISystemPlayers? players = null, Func<IReadOnlyList<NetworkAdapter>?>? adapters = null, IPcMachine? machine = null)
    {
        notices ??= new NoSystemNotices();
        players ??= new NoSystemPlayers();
        _dispatcher = dispatcher;
        Instance = instance;
        Texts = SavedTexts(instance);
        Theme = UiTheme.From(instance.ReadText(ThemeValue));
        FoldedGroups = UiMenu.From(instance.ReadText(FoldedGroupsValue));
        Profiles = new(Path.Combine(instance.DataFolder, "devices.json"));
        ActivityDevices = new(Profiles);
        Layout = ReadLayout();
        _status = new(() => Pcs is { IsOn: true });
        Pcs = new(instance, Profiles, () => Layout, () => Controller?.Target, OnNotice, EndOwnControl, EndControl, player, notices, players);
        _players = players;
        Cable = new(adapters ?? (() => []));
        Cable.Changed += RaiseChanged;
        Notices = new(instance, Pcs.Notices, notices, address => Profiles.DeviceOf(address)?.Name, () => FullScreen.IsShown);
        Notices.Changed += RaiseChanged;
        Clipboard = new(instance, Pcs.Sharing,
            history => new WindowsClipboard(Pcs.Sharing, Pcs.Files, history, address => Profiles.For(address)?.Name, Report));
        Clipboard.Changed += RaiseChanged;
        Share = new(() => Texts, () => instance.Network.Bind.Equals(IPAddress.Loopback) ? [new($"{IPAddress.Loopback}", instance.LinkName, false)] : ShareNetwork.Now(),
            TimeProvider.System);
        Share.Serving += () => SetThreadExecutionState(StayAwake);
        NetworkChange.NetworkAddressChanged += OnAddressChanged;
        _link = new(_phones, Pcs.Port);
        _flickTimer = new(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(FlickCheckMs) };
        _flickTimer.Tick += (_, _) => ShowFlick();
        _flick = new(Profiles, () => Layout, address => Pcs.Files.Receivers.Any(receiver => receiver.Address == address));
        Controller = new SwitchController(_link, Profiles, () => Layout, InputHook.MoveCursor,
            readClipboard: ReadClipboardAsync, pcs: Pcs.Entrance);
        Mouse = new(instance, Controller);
        Mouse.Changed += RaiseChanged;
        Controller.Reclaimed += Pcs.Remote.Reclaim;
        Pcs.Remote.Changed += OnControlledChanged;
        Pcs.Remote.PhoneStarted += _ => _dispatcher.BeginInvoke(ShowPhone);
        Pcs.Remote.Notice += OnRemoteNotice;
        Pcs.Changed += RaiseChanged;
        Pcs.Files.Changed += () => _dispatcher.BeginInvoke(OnFilesChanged);
        Pcs.Manager.Changed += () => _dispatcher.BeginInvoke(() => ManagedChanged?.Invoke());
        Pcs.SentTo += paths => _dispatcher.BeginInvoke(() => SendTo(paths));
        Pcs.Files.Serving += () => SetThreadExecutionState(StayAwake);
        Controller.Changed += OnControllerChanged;
        Controller.Notice += OnNotice;
        Controller.NoticeEnded += OnNoticeEnded;
        Controller.EntryRefused += OnEntryRefused;
        Pcs.Entrance.StatesChanged += RaiseChanged;
        Profiles.Changed += RaiseChanged;
        _link.DevicesChanged += RaiseChanged;
        _phones.Faulted += OnBluetoothFault;
        WatchActivity();
        Automations = new(new(Path.Combine(instance.DataFolder, AutomationsFile)), Activity, ActivityDevices, Profiles, IsAway,
            new AutomationActions(machine ?? new WindowsMachine(), EndControl, ShowPill).Start, instance.ReadSwitch(AutomationsValue), TimeProvider.System);
        Automations.Changed += RaiseChanged;
    }

    public AppInstance Instance { get; }
    public DeviceProfileStore Profiles { get; }
    public PcLink Pcs { get; }
    public ClipboardCenter Clipboard { get; }
    public NoticeCenter Notices { get; }
    public CableWatch Cable { get; }
    public QuickShare Share { get; }
    public SwitchController Controller { get; }
    public MouseCenter Mouse { get; }
    public ActivityLog Activity { get; } = new(TimeProvider.System);
    public ActivityDevices ActivityDevices { get; }
    public Automations Automations { get; }
    public ScreenLayout Layout { get; private set; }
    public IReadOnlyList<RemoteDevice> Devices => _link.Devices;
    public Texts Texts { get; private set; }
    public string Theme { get; private set; }
    public IReadOnlyList<string> FoldedGroups { get; private set; }
    public string Status => IsBusy && _status.Passing is { } passing ? Texts.Describe(passing)
        : Controller.IsBlocked ? Texts.Describe(new(MessageId.PhoneBlocked))
        : Controller.TargetName is { } target ? Texts.Format(UiWay.ControllingKey(IsTargetJoined, Controller.WayInUse), target)
        : Pcs.ControllerName is { } controller ? Texts.Format("pill.controlled", controller)
        : Texts.Describe(_status.Shown);
    public string? Refusal => _status.Refused is { } reason ? Texts.Describe(reason) : null;
    public object? RefusedPress => _status.Refused;
    public bool IsBusy => Controller.Target is not null || Pcs.Remote.Controller is not null;
    public bool IsMouseTaken => IsBusy && !Pcs.Remote.IsControlledByPhone;
    public string? ControllingPhone => Pcs.Remote.IsControlledByPhone ? Pcs.ControllerName : null;
    public DeviceProfile? PhoneToStop => Controller.Target is null ? Pcs.PhoneToStop : null;

    public event Action? Changed;
    public event Action? FilesChanged;
    public event Action? ManagedChanged;
    public event Action? FilesRequested;
    public event Action<string>? PillRequested;
    public event Action<string>? PhoneStarted;
    public event Action<FlickTarget?>? FlickChanged;

    public IReadOnlyList<string> WaitingFiles { get; private set; } = [];
    public bool MissesWindowsEnd { get; set; }
    public Func<bool> IsWindowActive { get; set; } = () => false;
    public bool IsFilesRequested { get; private set; }

    public bool StartsWithWindows
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            return run?.GetValue(Instance.KeyName) is not null;
        }
        set
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) run.SetValue(Instance.KeyName, $"\"{Environment.ProcessPath}\" {Instance.StartArguments}");
            else run.DeleteValue(Instance.KeyName, throwOnMissingValue: false);
        }
    }

    public async Task StartAsync()
    {
        try
        {
            _run = Task.Run(() => Controller.RunAsync(_stop.Token));
            _hook = new InputHook(new HookInput(Controller.Router, LocalMoved, Controller.ReturnLocal, Report));
            Clipboard.Start();
            await Pcs.StartAsync();
            await _phones.StartAsync();
            _status.Settle(new(MessageId.Ready));
            if (!Pcs.HasFailed) Report(_status.Normal);
        }
        catch (BluetoothUnavailableException error)
        {
            _status.Settle(error.Status, isWithoutBluetooth: true);
            if (!Pcs.HasFailed) Report(_status.Normal);
        }
        catch (Exception error)
        {
            _status.Settle(new(MessageId.StartFailed, error.Message));
            Report(_status.Normal);
        }
    }

    private void WatchActivity()
    {
        var recorder = new ActivityRecorder(Activity, ActivityDevices, Profiles, _link, TimeProvider.System);
        recorder.Watch(Controller);
        recorder.Watch(Pcs.Remote);
        recorder.Watch(Pcs.Files);
        recorder.Watch(Pcs.Manager);
        recorder.Watch(Pcs.Managed);
        recorder.Watch(Share);
    }

    public static Texts SavedTexts(AppInstance instance) =>
        Texts.For(instance.ReadText(LanguageValue) ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    public void SetLanguage(string language)
    {
        if (!Texts.Languages.Contains(language)) return;
        Instance.Write(LanguageValue, language);
        Texts = Texts.For(language);
        RaiseChanged();
    }

    public void SetTheme(string theme)
    {
        if (!UiTheme.All.Contains(theme)) return;
        Instance.Write(ThemeValue, theme);
        Theme = theme;
        RaiseChanged();
    }

    public void FoldGroup(string group, bool isFolded)
    {
        if (!UiMenu.Groups.Contains(group) || FoldedGroups.Contains(group) == isFolded) return;
        IReadOnlyList<string> groups = isFolded ? [.. FoldedGroups, group] : [.. FoldedGroups.Where(other => other != group)];
        Instance.Write(FoldedGroupsValue, UiMenu.Save(groups));
        FoldedGroups = groups;
        RaiseChanged();
    }

    public void SetAutomations(bool isOn)
    {
        Instance.Write(AutomationsValue, isOn ? 1 : 0);
        Automations.SetOn(isOn);
    }

    private bool IsAway(string address) => Profiles.DeviceOf(address) is { } known
        && known.IsAway(Pcs.IsOn, part => Devices.Any(device => device.Address == part));

    private void ShowPill(string text, string name) => _dispatcher.BeginInvoke(() =>
        PillRequested?.Invoke(Texts.Format(text, name.Length > 0 ? name : Texts["activity.unnamed"])));

    public void RefreshLayout()
    {
        Layout = ReadLayout();
        RaiseChanged();
    }

    public async Task CalibrateAsync(string address, Func<Task> nextClick, CancellationToken cancellationToken)
    {
        if (_calibration is not null) return;
        using var calibration = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _calibration = calibration;
        Controller.ReturnLocal();
        Controller.Calibrating = true;
        try
        {
            while (Controller.Target is not null) await Task.Delay(ReturnPollMs, calibration.Token);
            var (width, height) = await Calibrator.RunAsync(
                (dx, dy) => Controller.MoveForCalibrationAsync(address, dx, dy),
                nextClick, ms => Task.Delay(ms, calibration.Token), () => Environment.TickCount64, calibration.Token);
            await SaveAsync(() => Profiles.Update(address,
                profile => profile is { Approved: true } ? profile.Calibrated(width, height) : null));
        }
        catch (Exception)
        {
            Report(new(MessageId.CalibrationIncomplete));
        }
        finally
        {
            Controller.Calibrating = false;
            _calibration = null;
        }
    }

    public Task SaveAsync(Action save) => _saving = SaveAfterAsync(_saving, save);

    private async Task SaveAfterAsync(Task previous, Action save)
    {
        await previous.ConfigureAwait(false);
        try
        {
            await Task.Run(save).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Report(new(MessageId.SettingsFailed, error.Message));
        }
    }

    public void ReturnLocal()
    {
        Controller.ReturnLocal();
        _ = Task.Run(Pcs.Remote.Reclaim);
    }

    public void StopPhone(string address) => Task.Run(() => Pcs.Remote.Stop(address));

    public void RefuseWhileControlled() => OnNotice(new(MessageId.NotWhileControlled));

    public void ReleaseControl()
    {
        _calibration?.Cancel();
        Controller.ReturnLocal();
        Controller.Router.Reset();
        _hook?.Reinstall();
    }

    public void EndWithWindows()
    {
        Share.Dispose();
        WaitFor(WindowsEndTellLimit, Task.Run(Pcs.Managed.CancelCountdown), Task.Run(Pcs.Managed.StopRinging), Task.Run(EndOwnControl),
            Task.Run(Pcs.Remote.TakeBackAndWait), Task.Run(Pcs.Files.Dispose), _saving);
        WaitFor(WindowsEndCloseLimit, Task.Run(Pcs.CloseLinks), Task.Run(_phones.Dispose));
    }

    private static void WaitFor(TimeSpan limit, params Task[] parts)
    {
        try
        {
            Task.WaitAll(parts, limit);
        }
        catch (AggregateException)
        {
            return;
        }
    }

    private void EndControl()
    {
        try
        {
            EndOwnControl();
        }
        finally
        {
            Pcs.Remote.TakeBackAndWait();
        }
    }

    private void EndOwnControl()
    {
        _dispatcher.BeginInvoke(() => _calibration?.Cancel());
        Controller.ReturnLocal();
        if (!SpinWait.SpinUntil(() => Controller.Target is null, ReleaseLimit))
            throw new TimeoutException("The controlled device did not release its keys in time.");
    }

    public void Dispose()
    {
        Automations.Dispose();
        Controller.Router.SetRemote(false);
        _hook?.Dispose();
        _stop.Cancel();
        NetworkChange.NetworkAddressChanged -= OnAddressChanged;
        Share.Dispose();
        _saving.Wait(StopTimeout);
        if (_run is not null) Task.WaitAny([_run], StopTimeout);
        Clipboard.Dispose();
        Pcs.Dispose();
        Notices.Dispose();
        _players.Dispose();
        _phones.Dispose();
    }

    private void OnAddressChanged(object? sender, EventArgs e) => Share.RefreshNetworks();

    private static ScreenLayout ReadLayout() => new(System.Windows.Forms.Screen.AllScreens
        .OrderByDescending(screen => screen.Primary)
        .Select(screen => new ScreenRect(screen.DeviceName, screen.Bounds.Left, screen.Bounds.Top,
            screen.Bounds.Right, screen.Bounds.Bottom))
        .ToList());

    private async Task<string?> ReadClipboardAsync() => await _dispatcher.InvokeAsync(() =>
        System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : null);

    private void LocalMoved(int x, int y)
    {
        if (!Pcs.Remote.LocalMoved(x, y))
        {
            Controller.LocalMoved(x, y);
            Mouse.Moved(x, y);
        }
        if (!IsDragging) return;
        Interlocked.Exchange(ref _dragged, (long)x << 32 | (uint)y);
        if (Interlocked.Exchange(ref _dragPosted, 1) == 0) _dispatcher.BeginInvoke(ShowFlick);
    }

    private bool IsDragging => Pcs.Files.IsOn && Controller.Router is { Dragging: true, Remote: false };

    private void ShowFlick()
    {
        Interlocked.Exchange(ref _dragPosted, 0);
        var now = Environment.TickCount64;
        var isDragging = IsDragging;
        if (isDragging) _draggedAt = now;
        else if (now - _draggedAt < DropWaitMs) return;
        var dragged = Interlocked.Read(ref _dragged);
        var target = isDragging ? _flick.At((int)(dragged >> 32), (int)dragged, _flickShown) : null;
        _flickTimer.IsEnabled = target is not null;
        if (target == _flickShown) return;
        _flickShown = target;
        FlickChanged?.Invoke(target);
    }

    public void Flick(FlickTarget target, IReadOnlyList<string> paths)
    {
        var isSending = Pcs.Files.Send(target.Address, paths);
        PillRequested?.Invoke(isSending ? Texts.Format("files.sending", target.Name) : Texts.Describe(new(MessageId.FilesNotSent)));
    }

    private bool IsTargetJoined => Controller.Target is { } address && Profiles.DeviceOf(address) is { IsJoined: true };

    private void OnControllerChanged()
    {
        _status.TargetIs(Controller.Target);
        if (Controller.Target is not null)
        {
            Pcs.Remote.TakeBack();
            _hook?.Reinstall();
        }
        SetFastTimer();
        RaiseChanged();
    }

    private void OnControlledChanged()
    {
        Controller.Router.Controlled = Pcs.Remote.Controller is not null;
        SetFastTimer();
        RaiseChanged();
    }

    private void ShowPhone()
    {
        if (ControllingPhone is { } name) PhoneStarted?.Invoke(Texts.Format("pill.controlled", name));
    }

    private void OnRemoteNotice(StatusMessage notice)
    {
        if (notice.Id == MessageId.PhoneFlooded) OnEntryRefused(notice);
    }

    private void SetFastTimer()
    {
        lock (_timerGate)
        {
            var fast = Controller.Target is not null || Pcs.Remote.Controller is not null;
            if (fast == _fastTimer) return;
            _fastTimer = fast;
            _ = fast ? TimeBeginPeriod(1) : TimeEndPeriod(1);
        }
    }

    public void SendWaiting(string? address)
    {
        if (address is not null && !Pcs.Files.Send(address, WaitingFiles)) Report(new(MessageId.FilesNotSent));
        else WaitingFiles = [];
        FilesChanged?.Invoke();
    }

    public void FilesShown() => IsFilesRequested = false;

    private void SendTo(IReadOnlyList<string> paths)
    {
        var receivers = Pcs.Files.Receivers;
        if (receivers.Count == 1 && Pcs.Files.Send(receivers[0].Address, paths))
        {
            PillRequested?.Invoke(Texts.Format("files.sending", receivers[0].Name));
            return;
        }
        WaitingFiles = receivers.Count > 1 ? paths : [];
        IsFilesRequested = true;
        FilesRequested?.Invoke();
        FilesChanged?.Invoke();
    }

    private void OnFilesChanged()
    {
        var isRunning = Pcs.Files.Exchanges.Any(exchange => exchange.State == FileExchangeState.Running);
        _ = SetThreadExecutionState(isRunning ? KeepState | StayAwake : KeepState);
        if (Pcs.Files.Receivers.Count == 0) WaitingFiles = [];
        FilesChanged?.Invoke();
    }

    private void OnNotice(StatusMessage notice)
    {
        if (notice.Id == MessageId.PhoneBlocked) return;
        if (_status.Pass(notice)) _ = EndPassingAsync(notice);
        Report(notice);
    }

    private void OnEntryRefused(StatusMessage reason) => _dispatcher.BeginInvoke(() =>
    {
        if (IsWindowActive()) return;
        _status.Refuse(reason);
        _ = EndPassingAsync(reason);
        Changed?.Invoke();
    });

    private async Task EndPassingAsync(StatusMessage notice)
    {
        await Task.Delay(PassingMs).ConfigureAwait(false);
        if (_status.EndPassing(notice)) RaiseChanged();
    }

    private void OnNoticeEnded(StatusMessage notice)
    {
        if (_status.End(notice)) RaiseChanged();
    }

    private void OnBluetoothFault(StatusMessage fault)
    {
        if (fault.Id == MessageId.BluetoothStopped) _status.Settle(fault, isWithoutBluetooth: true);
        Report(fault);
    }

    public void Report(StatusMessage status)
    {
        _status.Show(status);
        RaiseChanged();
    }

    private void RaiseChanged() => _dispatcher.BeginInvoke(() => Changed?.Invoke());

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint milliseconds);

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint state);
}
