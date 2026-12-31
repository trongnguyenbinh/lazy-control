using System.Windows;
using LazyControl.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace LazyControl;

public partial class App : Application
{
    private Mutex? _single;
    private AppHost? _host;
    private MainWindow? _window;
    private ManageWindow? _manage;
    private Forms.NotifyIcon? _tray;
    private SessionEnd? _sessionEnd;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var instance = AppInstance.From(e.Args);
        if (AppInstance.SentPaths(e.Args) is { } paths)
        {
            if (paths.Count > 0 && !SendToMenu.Hand(instance, paths))
                MessageBox.Show(AppHost.SavedTexts(instance)["app.notRunning"], "Lazy Control");
            Shutdown();
            return;
        }
        _single = new Mutex(true, instance.MutexName, out var first);
        if (!first)
        {
            MessageBox.Show(AppHost.SavedTexts(instance)["app.alreadyRunning"], "Lazy Control");
            Shutdown();
            return;
        }

        _host = new AppHost(Dispatcher, instance, notices: new WindowsNotices(), players: new WindowsPlayers(), adapters: WindowsAdapters.Read);
        _sessionEnd = new SessionEnd(OnWindowsEnds, _host.Pcs.Managed.WindowsStays);
        _host.MissesWindowsEnd = !_sessionEnd.IsWatching;
        _window = new MainWindow(_host);
        _host.IsWindowActive = () => _window.IsActive;
        _tray = CreateTray(_host);
        var pill = new PillWindow();
        var pillText = new PillText();
        _host.Changed += () =>
        {
            if (pillText.Next(_host.IsMouseTaken ? _host.Status : null, _host.Refusal, _host.RefusedPress) is not { } change) return;
            switch (change.Action)
            {
                case PillAction.Control:
                    pill.ShowDevice(change.Text);
                    break;
                case PillAction.Reason:
                    pill.ShowReason(change.Text);
                    break;
                case PillAction.Back:
                    pill.ShowLocal(_host.Texts["pill.local"]);
                    break;
                case PillAction.Hide:
                    pill.End();
                    break;
            }
        };
        _host.FilesRequested += ShowWindow;
        _host.PhoneStarted += text =>
        {
            pillText.Cover();
            pill.ShowPhone(text);
        };
        _host.Changed += () =>
        {
            if (_host.ControllingPhone is null) pill.EndPhone();
        };
        void ShowOnPill(string text)
        {
            if (_host.IsMouseTaken) return;
            pillText.Cover();
            pill.ShowLocal(text);
        }
        _host.PillRequested += ShowOnPill;
        var edge = new EdgeDrop(name => ShowOnPill(_host.Texts.Format("files.flick", name)), _host.Flick);
        _host.FlickChanged += edge.ShowAt;
        var ring = new RingWindow();
        _host.Mouse.Shaken += () => Dispatcher.BeginInvoke(() =>
        {
            if (!_host.IsMouseTaken) ring.Present();
        });
        _host.Changed += () =>
        {
            if (_host.IsMouseTaken) ring.End();
        };
        var notices = new NoticeWindow(_host.Notices, () => _host.Texts);
        _host.Notices.CardRequested += card => Dispatcher.BeginInvoke(() => notices.Present(card));
        _host.Notices.Sharing.Changed += () => Dispatcher.BeginInvoke(notices.Refresh);
        _host.Notices.ReplyRequested += () => Dispatcher.BeginInvoke(ShowWindow);
        _host.Pcs.Managed.Changed += () => Dispatcher.BeginInvoke(ShowManage);
        _host.Changed += () =>
        {
            if (_manage is not null) ShowManage();
        };
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerChanged;
        if (!e.Args.Contains(AppInstance.TrayArgument)) _window.Show();
        await _host.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Pcs.Managed.CancelCountdown();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerChanged;
        _tray?.Dispose();
        _host?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }

    private Forms.NotifyIcon CreateTray(AppHost host)
    {
        DeviceProfile? offered = null;
        var menu = new Forms.ContextMenuStrip();
        var open = menu.Items.Add("", null, (_, _) => ShowWindow());
        var back = menu.Items.Add("", null, (_, _) => EndControl());
        var exit = menu.Items.Add("", null, (_, _) => Shutdown());
        var normal = new System.Drawing.Icon(GetResourceStream(new Uri("logo.ico", UriKind.Relative)).Stream, Forms.SystemInformation.SmallIconSize);
        var controlled = TrayLook.DrawControlled(Forms.SystemInformation.SmallIconSize);
        var unseen = TrayLook.DrawUnseen(normal, Forms.SystemInformation.SmallIconSize);
        var tray = new Forms.NotifyIcon { ContextMenuStrip = menu };
        Describe();
        tray.Visible = true;
        host.Changed += Describe;
        tray.Disposed += (_, _) => host.Changed -= Describe;
        tray.DoubleClick += (_, _) => ShowWindow();
        return tray;

        void EndControl()
        {
            if (offered is null) host.ReturnLocal();
            else host.StopPhone(offered.Address);
        }

        void Describe()
        {
            offered = host.PhoneToStop;
            tray.Text = TrayLook.Tooltip(host.Texts, host.ControllingPhone, host.Notices.HasUnseen);
            tray.Icon = host.ControllingPhone is not null ? controlled : host.Notices.HasUnseen ? unseen : normal;
            open.Text = host.Texts["tray.open"];
            back.Text = offered is null ? host.Texts["tray.return"] : host.Texts.Format("remote.stop", offered.Name).Replace("&", "&&");
            exit.Text = host.Texts["tray.exit"];
        }
    }

    private void ShowWindow()
    {
        _window!.Show();
        if (_window.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(_window);
        _window.Activate();
    }

    private void OnWindowsEnds()
    {
        _tray?.Dispose();
        _tray = null;
        _host!.EndWithWindows();
        Shutdown();
    }

    private void ShowManage()
    {
        var texts = _host!.Texts;
        var managed = _host.Pcs.Managed;
        var countdown = managed.Countdown is { } running
            ? new CountdownText(texts.Format($"countdown.{running.Kind}", running.PcName), texts.Format("countdown.left", $"{running.SecondsLeft}"),
                running.SecondsLeft)
            : null;
        var ringing = managed.RingingFor is { } name ? texts.Format("ringing.text", name) : null;
        if (countdown is null && ringing is null)
        {
            _manage?.End();
            _manage = null;
            return;
        }
        var isNew = _manage is null;
        _manage ??= new ManageWindow(() => Finish(managed.CancelCountdown), () => Finish(managed.StopRinging));
        _manage.Describe(countdown, texts["countdown.cancel"], ringing, texts["ringing.stop"]);
        if (isNew) _manage.Show();
    }

    private async void Finish(Action end)
    {
        await Task.Run(end);
        ShowManage();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => _host?.RefreshLayout());

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        _host?.ReleaseControl();
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
        {
            var isLocked = e.Reason == SessionSwitchReason.SessionLock;
            _host?.Pcs.Remote.SetLocked(isLocked);
            _host?.Pcs.Managed.SetLocked(isLocked);
            _host?.Notices.SetLocked(isLocked);
            _host?.Pcs.Looks.SetLocked(isLocked);
        }
    }

    private void OnPowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) _host?.Pcs.Managed.CancelCountdown();
        if (e.Mode is PowerModes.Suspend or PowerModes.Resume) _host?.ReleaseControl();
        if (e.Mode == PowerModes.Suspend) _host?.Pcs.Managed.StopRinging();
        if (e.Mode == PowerModes.Resume) _host?.Clipboard.RemoveExpired();
    }
}
