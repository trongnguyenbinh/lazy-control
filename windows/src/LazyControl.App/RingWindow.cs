using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Pointer = System.Windows.Forms.Cursor;

namespace LazyControl;

public sealed partial class RingWindow : Window
{
    private const double Side = 160;
    private const double Diameter = 90;
    private const double OutlineWidth = 10;
    private const double RingWidth = 6;
    private const double StartScale = 1.7;
    private const int AnimationMs = 220;
    private static readonly TimeSpan ShownFor = TimeSpan.FromMilliseconds(1200);
    private static readonly Color Accent = Color.FromRgb(0x7A, 0x5C, 0xF0);
    private readonly DispatcherTimer _hide = new() { Interval = ShownFor };
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly Grid _ring;
    private PassiveWindow? _passive;
    private System.Drawing.Point? _placed;
    private bool _isShown;

    public RingWindow()
    {
        InitializeComponent();
        Width = Height = Side;
        _ring = new Grid
        {
            Width = Diameter, Height = Diameter, Opacity = 0, RenderTransform = _scale, RenderTransformOrigin = new(0.5, 0.5),
            Children = { Circle(Colors.White, 0, OutlineWidth), Circle(Accent, (OutlineWidth - RingWidth) / 2, RingWidth) }
        };
        Content = _ring;
        _hide.Tick += (_, _) => End();
        SourceInitialized += (_, _) => _passive = new(this);
    }

    public void Present()
    {
        _hide.Stop();
        _hide.Start();
        if (_isShown) return;
        _isShown = true;
        CompositionTarget.Rendering -= OnRendering;
        CompositionTarget.Rendering += OnRendering;
        if (!IsVisible) Show();
        _placed = null;
        Place();
        Fade(1);
        var scale = new DoubleAnimation(StartScale, 1, Duration()) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
    }

    public void End()
    {
        _hide.Stop();
        if (!_isShown) return;
        _isShown = false;
        Fade(0);
    }

    protected override void OnClosing(CancelEventArgs e) => e.Cancel = true;

    protected override void OnClosed(EventArgs e)
    {
        _hide.Stop();
        CompositionTarget.Rendering -= OnRendering;
        _passive?.Dispose();
        _passive = null;
        base.OnClosed(e);
    }

    private static Ellipse Circle(Color color, double margin, double width) =>
        new() { Stroke = new SolidColorBrush(color), StrokeThickness = width, Margin = new(margin) };

    private static TimeSpan Duration() => TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? AnimationMs : 0);

    private void Fade(double opacity)
    {
        var fade = new DoubleAnimation(opacity, Duration());
        fade.Completed += (_, _) => Rest();
        _ring.BeginAnimation(OpacityProperty, fade);
    }

    private void Rest()
    {
        if (_isShown) return;
        CompositionTarget.Rendering -= OnRendering;
        Hide();
    }

    private void OnRendering(object? sender, EventArgs e) => Place();

    private void Place()
    {
        var size = VisualTreeHelper.GetDpi(this);
        var cursor = Pointer.Position;
        var place = new System.Drawing.Point(cursor.X - (int)(Side * size.DpiScaleX / 2), cursor.Y - (int)(Side * size.DpiScaleY / 2));
        if (place == _placed) return;
        _placed = place;
        _passive?.MoveTo(place.X, place.Y);
    }
}
