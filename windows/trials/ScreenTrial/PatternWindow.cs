using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenTrial;

internal sealed class PatternWindow : Window
{
    private const int CodeBits = 32;
    private const int CodeBlock = 32;
    private const int BarCount = 24;
    private const int NoiseSize = 512;
    private const int NoiseStep = 6;

    private readonly int _width;
    private readonly int _height;
    private readonly int _left;
    private readonly bool _isBehind;
    private readonly Typeface _typeface = new("Consolas");
    private readonly ImageBrush? _noise;
    private int _number;

    public PatternWindow(Options options)
    {
        _width = options.Width;
        _height = options.Height;
        _left = options.PatternLeft;
        _isBehind = options.IsBehind;
        if (options.IsHardContent) _noise = CreateNoise();
        Title = "Lazy Control screen trial";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        Left = _left;
        Top = 0;
        ShowInTaskbar = false;
        Background = null;
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(AllowAnySize);
        CompositionTarget.Rendering += (_, _) => InvalidateVisual();
    }

    public void Open()
    {
        Show();
        PlaceWindow();
        PlaceWindow();
        Console.WriteLine(new WindowInteropHelper(this).Handle);
    }

    private static ImageBrush CreateNoise()
    {
        var pixels = new byte[NoiseSize * NoiseSize * 4];
        new Random(1).NextBytes(pixels);
        var picture = BitmapSource.Create(NoiseSize, NoiseSize, 96, 96, PixelFormats.Bgr32, null, pixels, NoiseSize * 4);
        return new ImageBrush(picture) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute };
    }

    private static nint AllowAnySize(nint window, int message, nint first, nint second, ref bool isHandled)
    {
        if (message != Native.LimitsMessage) return 0;
        isHandled = true;
        Native.AllowAnySize(second);
        return 0;
    }

    private void PlaceWindow() =>
        Native.Place(new WindowInteropHelper(this).Handle, _isBehind ? Native.BottomWindow : 0, _left, 0, _width, _height);

    protected override void OnRender(DrawingContext drawing)
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        drawing.PushTransform(new ScaleTransform(1 / scale, 1 / scale));
        drawing.DrawRectangle(Brushes.DarkSlateGray, null, new Rect(0, 0, _width, _height));
        _number++;
        for (var bar = 0; bar < BarCount; bar++)
        {
            var left = (bar * _width / BarCount + _number * 8) % _width;
            var brush = new SolidColorBrush(Color.FromRgb((byte)(bar * 10), (byte)(255 - bar * 9), (byte)(bar * 37)));
            drawing.DrawRectangle(brush, null, new Rect(left, 100 + bar * 20, _width / BarCount, _height / 2));
        }
        if (_noise is not null)
        {
            _noise.Viewport = new Rect(_number * NoiseStep % NoiseSize, _number * NoiseStep % NoiseSize, NoiseSize, NoiseSize);
            drawing.DrawRectangle(_noise, null, new Rect(0, _height / 4.0, _width, _height / 2.0));
        }
        var text = string.Join('\n', Enumerable.Range(0, 20).Select(line => $"Line {line} of picture {_number}: the quick brown fox jumps over the lazy dog"));
        drawing.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 24, Brushes.White, 1), new Point(40, _height / 2.0));
        var code = (uint)(long)Clock.Now;
        for (var bit = 0; bit < CodeBits; bit++)
            drawing.DrawRectangle((code >> bit & 1) == 1 ? Brushes.White : Brushes.Black, null, new Rect(bit * CodeBlock, 0, CodeBlock, CodeBlock));
        drawing.Pop();
    }
}
