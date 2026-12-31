using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Screen = System.Windows.Forms.Screen;

namespace LazyControl;

public partial class PillWindow : Window
{
    private static readonly TimeSpan LocalTime = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan PhoneTime = TimeSpan.FromSeconds(4);
    private readonly DispatcherTimer _hide = new();
    private bool _showsPhone;
    private PassiveWindow? _passive;

    public PillWindow()
    {
        InitializeComponent();
        _hide.Tick += (_, _) => End();
        SourceInitialized += (_, _) => _passive = new(this);
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    public void ShowDevice(string text) => Present(text, null, isControlled: true);

    public void ShowPhone(string text)
    {
        Present(text, PhoneTime, isControlled: true);
        _showsPhone = true;
    }

    public void EndPhone()
    {
        if (_showsPhone) End();
    }

    public void ShowReason(string text) => Present(text, null, isControlled: false);

    public void ShowLocal(string text) => Present(text, LocalTime, isControlled: false);

    public void End()
    {
        _showsPhone = false;
        _hide.Stop();
        Animate(visible: false);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Place);
    }

    protected override void OnClosing(CancelEventArgs e) => e.Cancel = true;

    protected override void OnClosed(EventArgs e)
    {
        _hide.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _passive?.Dispose();
        _passive = null;
        base.OnClosed(e);
    }

    private void Present(string text, TimeSpan? time, bool isControlled)
    {
        _showsPhone = false;
        _hide.Stop();
        Label.Text = text;
        Dot.Opacity = isControlled ? 1 : 0.35;
        if (!IsVisible) Show();
        Place();
        Animate(visible: true);
        if (time is not { } limit) return;
        _hide.Interval = limit;
        _hide.Start();
    }

    private void Animate(bool visible)
    {
        var duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 220 : 0);
        IEasingFunction ease = visible ? new BackEase { Amplitude = 0.4 } : new CubicEase();
        Pill.BeginAnimation(OpacityProperty, new DoubleAnimation(visible ? 1 : 0, duration));
        Slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(visible ? 0 : -24, duration) { EasingFunction = ease });
    }

    private void Place()
    {
        if (_passive is null || Screen.PrimaryScreen is not { } screen) return;
        var area = screen.WorkingArea;
        var width = (int)Math.Ceiling(ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX);
        _passive.MoveTo(area.Left + (area.Width - width) / 2, area.Top);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Place();

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Place);
}
