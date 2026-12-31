using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Windows.Graphics.Capture;

namespace ScreenTrial;

internal sealed class Trial(Options options) : IDisposable
{
    private const int SlotCount = 3;
    private const int MostOnTheWay = 3;
    private const int RingSize = 32 * 1024 * 1024;
    private const int WarmUpSeconds = 3;
    private const int SettleTime = 500;
    private const int PatternExitWait = 3000;
    private const double EarlyBy = 4;
    private const int CopyToDescribe = 30;
    private static readonly TimeSpan ReadyWait = TimeSpan.FromSeconds(10);
    private const int ViewerWidth = 960;
    private const int ViewerHeight = 540;

    private sealed class Times
    {
        public long Stamp;
        public double Arrived, Copied, Encoded, Received, Shown, Drawn;
        public int Size;
    }

    private readonly Options _options = options;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly ConcurrentDictionary<int, Times> _times = new();
    private readonly ConcurrentQueue<int> _freeSlots = new(Enumerable.Range(0, SlotCount));
    private readonly TaskCompletionSource _isEncoderReady = new();
    private readonly TaskCompletionSource _isViewerReady = new();
    private readonly List<CoreWebView2SharedBuffer> _slots = [];
    private readonly List<nint> _slotPointers = [];
    private readonly Link _link = new();
    private Process? _pattern;
    private WindowCapture? _capture;
    private Page? _encoder;
    private Page? _viewer;
    private Window? _viewerWindow;
    private Window? _encoderWindow;
    private CoreWebView2SharedBuffer? _encoded;
    private CoreWebView2SharedBuffer? _toViewer;
    private int _viewerOffset;
    private int _number;
    private int _onTheWay;
    private int _arrived;
    private int _busy;
    private double _due;
    private string? _failure;

    public async Task ShowBorderAsync()
    {
        StartPattern(isBehind: false);
        _capture = new WindowCapture(await PatternHandleAsync(), _pattern!.Id);
        _capture.Start();
        Console.WriteLine($"border: {_capture.Border}. Look at the test window for {_options.Seconds} s: is there a coloured frame around it?");
        await Task.Delay(TimeSpan.FromSeconds(_options.Seconds));
    }

    public async Task RunAsync()
    {
        StartPattern(_options.IsBehind);
        _capture = new WindowCapture(await PatternHandleAsync(), _pattern!.Id);
        Console.WriteLine($"trial: {_options.Width}x{_options.Height} at {_options.PicturesPerSecond}, {_options.Megabits} Mbit/s, {(_options.IsHardware ? "hardware" : "software")}, encoder {(_options.IsHidden ? "hidden" : "visible")}, {(_options.IsDirectCopy ? "direct" : "bitmap")} copy, {(_options.IsHardContent ? "hard" : "easy")} content");
        Console.WriteLine($"captured size: {_capture.Size.Width}x{_capture.Size.Height}, border: {_capture.Border}");
        await _link.OpenAsync();
        await OpenPagesAsync();
        _link.Failed += error => _failure ??= $"link: {error}";
        _link.Received += (number, isKey, content) => _dispatcher.InvokeAsync(() => ShowOnViewer(number, isKey, content), DispatcherPriority.Send);
        _capture.Arrived += Take;
        _capture.Start();
        await Task.Delay(TimeSpan.FromSeconds(WarmUpSeconds));
        var first = Volatile.Read(ref _number);
        var arrivedBefore = Volatile.Read(ref _arrived);
        var before = Usage();
        var started = Clock.Now;
        await Task.Delay(TimeSpan.FromSeconds(_options.Seconds));
        var elapsed = Clock.Now - started;
        var after = Usage();
        var last = Volatile.Read(ref _number);
        var arrived = Volatile.Read(ref _arrived) - arrivedBefore;
        await Task.Delay(SettleTime);
        if (_failure is not null) throw new InvalidOperationException(_failure);
        Report(first, last, arrived, elapsed, before, after);
    }

    private void StartPattern(bool isBehind)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in (string[])["pattern", $"size={_options.Width}x{_options.Height}", $"behind={(isBehind ? "yes" : "no")}", $"content={(_options.IsHardContent ? "hard" : "easy")}", $"screen={_options.ScreenLeft},{_options.ScreenWidth}"])
            start.ArgumentList.Add(argument);
        _pattern = Process.Start(start)!;
    }

    private async Task<nint> PatternHandleAsync() =>
        nint.Parse(await _pattern!.StandardOutput.ReadLineAsync() ?? throw new InvalidOperationException("The test window did not open."));

    private async Task OpenPagesAsync()
    {
        nint parent = Native.MessageOnlyParent;
        if (!_options.IsHidden)
        {
            _encoderWindow = CreateWindow("Screen trial encoder", _options.ScreenLeft, 320, 180);
            parent = new WindowInteropHelper(_encoderWindow).Handle;
        }
        _encoder = await Page.OpenAsync("encoder", parent, 320, 180);
        _viewerWindow = CreateWindow("Screen trial viewer", _options.ScreenLeft + 320, ViewerWidth, ViewerHeight);
        _viewer = await Page.OpenAsync("viewer", new WindowInteropHelper(_viewerWindow).Handle, ViewerWidth, ViewerHeight);
        _encoder.Received += FromEncoder;
        _viewer.Received += FromViewer;
        await _viewer.SetClockAsync();
        for (var slot = 0; slot < SlotCount; slot++)
            _slots.Add(_encoder.Share((ulong)_capture!.Size.Width * (ulong)_capture.Size.Height * 4, false, new { slot }));
        _slotPointers.AddRange(_slots.Select(slot => slot.Buffer));
        _encoded = _encoder.Share(RingSize, true, new { slot = -1 });
        _toViewer = _viewer.Share(RingSize, false, new { slot = -1 });
        var setup = new
        {
            type = "start", codec = _options.Width > 1920 ? "avc1.640033" : "avc1.64002a", width = _capture!.Size.Width, height = _capture.Size.Height,
            fps = _options.PicturesPerSecond, bitRate = _options.Megabits * 1_000_000, coding = _options.IsHardware ? "prefer-hardware" : "prefer-software",
        };
        _viewer.Post(setup);
        await _isViewerReady.Task.WaitAsync(ReadyWait);
        _encoder.Post(setup);
        await _isEncoderReady.Task.WaitAsync(ReadyWait);
    }

    private static Window CreateWindow(string title, int left, int width, int height)
    {
        var window = new Window { Title = title, Left = left, Top = 0, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        for (var pass = 0; pass < 2; pass++)
            Native.Place(new WindowInteropHelper(window).Handle, Native.TopmostWindow, left, 0, width, height);
        return window;
    }

    private void Take(Direct3D11CaptureFrame frame)
    {
        var now = Clock.Now;
        Interlocked.Increment(ref _arrived);
        if (now < _due - EarlyBy) return;
        if (Volatile.Read(ref _onTheWay) >= MostOnTheWay || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            if (!_freeSlots.TryDequeue(out var slot)) return;
            var interval = 1000.0 / _options.PicturesPerSecond;
            _due = Math.Max(_due + interval, now);
            var times = new Times { Arrived = now, Stamp = (long)(now * 1000) };
            if (_options.IsDirectCopy) _capture!.CopyDirectly(frame, _slotPointers[slot]);
            else WindowCapture.CopyThroughBitmap(frame, _slotPointers[slot], _capture!.Size.Width, _capture.Size.Height);
            times.Copied = Clock.Now;
            if (Volatile.Read(ref _number) == CopyToDescribe) DescribeCopy(slot);
            var number = _number + 1;
            _times[number] = times;
            Volatile.Write(ref _number, number);
            Interlocked.Increment(ref _onTheWay);
            _dispatcher.InvokeAsync(() => _encoder!.Post(new { type = "picture", slot, number, stamp = times.Stamp, isKey = number == 1 }), DispatcherPriority.Send);
        }
        catch (Exception error)
        {
            _failure ??= $"copy: {error}";
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    private unsafe void DescribeCopy(int slot)
    {
        var pixels = new ReadOnlySpan<byte>((byte*)_slotPointers[slot], _capture!.Size.Width * _capture.Size.Height * 4);
        Console.WriteLine($"copied picture: {pixels.Length - pixels.Count((byte)0)} of {pixels.Length} bytes are not zero");
    }

    private unsafe void FromEncoder(JsonElement message)
    {
        switch (message.GetProperty("type").GetString())
        {
            case "ready":
                Console.WriteLine($"encoder: {message.GetProperty("about").GetString()}");
                _isEncoderReady.TrySetResult();
                break;
            case "free":
                var slot = message.GetProperty("slot").GetInt32();
                if (slot >= 0 && slot < SlotCount && !_freeSlots.Contains(slot)) _freeSlots.Enqueue(slot);
                else _failure ??= "The encoder page named a wrong buffer.";
                break;
            case "chunk":
                var number = message.GetProperty("number").GetInt32();
                var size = message.GetProperty("size").GetInt32();
                var offset = message.GetProperty("offset").GetInt32();
                if (offset < 0 || size < 1 || size > RingSize - offset || !_times.TryGetValue(number, out var sent))
                {
                    _failure ??= "The encoder page sent wrong numbers.";
                    break;
                }
                var content = new ReadOnlySpan<byte>((byte*)_encoded!.Buffer + offset, size);
                sent.Encoded = Clock.Now;
                sent.Size = size;
                _link.Send(number, message.GetProperty("isKey").GetBoolean(), content);
                break;
            case "failed":
                _failure ??= $"encoder: {message.GetProperty("about").GetString()}";
                _isEncoderReady.TrySetException(new InvalidOperationException(_failure));
                break;
        }
    }

    private void ShowOnViewer(int number, bool isKey, byte[] content)
    {
        _times[number].Received = Clock.Now;
        if (_viewerOffset + content.Length > RingSize) _viewerOffset = 0;
        Marshal.Copy(content, 0, _toViewer!.Buffer + _viewerOffset, content.Length);
        _viewer!.Post(new { type = "chunk", number, stamp = _times[number].Stamp, isKey, offset = _viewerOffset, size = content.Length });
        _viewerOffset += content.Length;
    }

    private void FromViewer(JsonElement message)
    {
        switch (message.GetProperty("type").GetString())
        {
            case "ready":
                Console.WriteLine($"viewer: {message.GetProperty("about").GetString()}");
                _isViewerReady.TrySetResult();
                break;
            case "shown":
                if (!_times.TryGetValue(message.GetProperty("number").GetInt32(), out var times))
                {
                    _failure ??= "The viewer page sent a wrong number.";
                    break;
                }
                Interlocked.Decrement(ref _onTheWay);
                times.Shown = _viewer!.ToHostTime(message.GetProperty("at").GetDouble());
                var code = message.GetProperty("code");
                if (code.ValueKind == JsonValueKind.Number && code.GetUInt32() != 0) times.Drawn = times.Shown - unchecked((int)((uint)(long)times.Shown - code.GetUInt32()));
                break;
            case "failed":
                _failure ??= $"viewer: {message.GetProperty("about").GetString()}";
                _isViewerReady.TrySetException(new InvalidOperationException(_failure));
                break;
        }
    }

    private (double App, double Encoder, double Viewer) Usage()
    {
        using var own = Process.GetCurrentProcess();
        return (own.TotalProcessorTime.TotalMilliseconds, _encoder!.ProcessorTime(), _viewer!.ProcessorTime());
    }

    private void Report(int first, int last, int arrived, double elapsed, (double App, double Encoder, double Viewer) before, (double App, double Encoder, double Viewer) after)
    {
        var taken = Enumerable.Range(first + 1, last - first).Select(number => _times[number]).ToList();
        var shown = taken.Where(times => times.Shown > 0).ToList();
        Console.WriteLine($"pictures per second: captured {arrived * 1000 / elapsed:0.0}, compressed {taken.Count * 1000 / elapsed:0.0}, shown {shown.Count * 1000 / elapsed:0.0}");
        Console.WriteLine($"bit rate: {shown.Sum(times => (long)times.Size) * 8 / elapsed / 1000:0.0} Mbit/s");
        Console.WriteLine($"processor cores: app {(after.App - before.App) / elapsed:0.00}, encoder pages {(after.Encoder - before.Encoder) / elapsed:0.00}, viewer pages {(after.Viewer - before.Viewer) / elapsed:0.00}");
        Console.WriteLine("ms                         50%    95%    99%   most");
        Print("copy from graphics", shown.Select(times => times.Copied - times.Arrived));
        Print("compress", shown.Select(times => times.Encoded - times.Copied));
        Print("carry over TLS", shown.Select(times => times.Received - times.Encoded));
        Print("decode and draw", shown.Select(times => times.Shown - times.Received));
        Print("arrived to shown", shown.Select(times => times.Shown - times.Arrived));
        Print("test window to shown", shown.Where(times => times.Drawn > 0).Select(times => times.Shown - times.Drawn));
    }

    private static void Print(string name, IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        if (sorted.Count == 0) { Console.WriteLine($"{name,-22} none"); return; }
        double At(double share) => sorted[Math.Min(sorted.Count - 1, (int)(share * sorted.Count))];
        Console.WriteLine($"{name,-22}{At(0.5),7:0.0}{At(0.95),7:0.0}{At(0.99),7:0.0}{sorted[^1],7:0.0}  ({sorted.Count})");
    }

    public void Dispose()
    {
        SpinWait.SpinUntil(() => Interlocked.CompareExchange(ref _busy, 1, 0) == 0, ReadyWait);
        _capture?.Dispose();
        _link.Dispose();
        _encoder?.Dispose();
        _viewer?.Dispose();
        _viewerWindow?.Close();
        _encoderWindow?.Close();
        _pattern?.StandardInput.Close();
        if (_pattern?.WaitForExit(PatternExitWait) == false) _pattern.Kill();
        _pattern?.Dispose();
    }
}
