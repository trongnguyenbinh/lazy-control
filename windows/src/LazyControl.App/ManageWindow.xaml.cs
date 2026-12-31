using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace LazyControl;

public sealed record CountdownText(string Message, string Left, int Seconds);

public partial class ManageWindow : Window
{
    private const int QuietMs = 500;
    private static readonly int[] SpokenSeconds = [10, 5];
    private readonly Action _cancel;
    private readonly Action _stop;
    private Button? _main;
    private int _spoken = -1;
    private long _busyAt;
    private bool _ended;

    public ManageWindow(Action cancel, Action stop)
    {
        _cancel = cancel;
        _stop = stop;
        InitializeComponent();
    }

    public void Describe(CountdownText? countdown, string cancel, string? ringing, string stop)
    {
        CancelButton.Content = cancel;
        StopButton.Content = stop;
        CountdownPart.Visibility = countdown is null ? Visibility.Collapsed : Visibility.Visible;
        RingingPart.Visibility = ringing is null ? Visibility.Collapsed : Visibility.Visible;
        ShowCountdown(countdown);
        if (RingingMessage.Text != (ringing ?? ""))
        {
            RingingMessage.Text = ringing ?? "";
            if (ringing is not null) Announce(RingingMessage, ringing);
        }
        AutomationProperties.SetHelpText(CancelButton, countdown?.Message ?? "");
        AutomationProperties.SetHelpText(StopButton, ringing ?? "");
        AutomationProperties.SetName(this, string.Join(" ", new[] { countdown?.Message, ringing }.OfType<string>()));
        SetMain(countdown is null ? StopButton : CancelButton);
    }

    public void End()
    {
        _ended = true;
        Close();
    }

    private void ShowCountdown(CountdownText? countdown)
    {
        if (countdown is null)
        {
            _spoken = -1;
            return;
        }
        var spoken = SpokenSeconds.Count(mark => countdown.Seconds <= mark);
        var isNews = spoken != _spoken || CountdownMessage.Text != countdown.Message;
        _spoken = spoken;
        CountdownMessage.Text = countdown.Message;
        TimeLeft.Text = countdown.Left;
        if (isNews) Announce(CountdownMessage, $"{countdown.Message} {countdown.Left}");
    }

    private void SetMain(Button main)
    {
        if (_main == main) return;
        _main = main;
        _busyAt = Environment.TickCount64;
        foreach (var button in new[] { CancelButton, StopButton }) button.IsDefault = button.IsCancel = button == main;
        FocusManager.SetFocusedElement(this, main);
    }

    private static void Announce(TextBlock text, string message) => UIElementAutomationPeer.CreatePeerForElement(text).RaiseNotificationEvent(
        AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantAll, message, text.Name);

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (CountdownPart.IsVisible) Announce(CountdownMessage, $"{CountdownMessage.Text} {TimeLeft.Text}");
        if (RingingPart.IsVisible) Announce(RingingMessage, RingingMessage.Text);
    }

    protected override void OnActivated(EventArgs e)
    {
        _busyAt = Environment.TickCount64;
        base.OnActivated(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var now = Environment.TickCount64;
        if (e.Key is Key.Space or Key.Enter or Key.Escape && (e.IsRepeat || now - _busyAt < QuietMs)) e.Handled = true;
        _busyAt = now;
        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_ended)
        {
            e.Cancel = true;
            Dispatcher.BeginInvoke(_main == CancelButton ? _cancel : _stop);
        }
        base.OnClosing(e);
    }

    private void OnCancel(object sender, RoutedEventArgs e) => _cancel();

    private void OnStop(object sender, RoutedEventArgs e) => _stop();
}
