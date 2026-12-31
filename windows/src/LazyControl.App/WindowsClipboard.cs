using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LazyControl.Core;

namespace LazyControl;

public sealed class WindowsClipboard : ISystemClipboard
{
    private const string Png = "PNG";
    private const int ClipboardUpdate = 0x031D;
    private const int Attempts = 10;
    private const int RetryMs = 30;
    private static readonly IntPtr MessageOnly = new(-3);
    private readonly ClipboardSharing _sharing;
    private readonly FileSharing _files;
    private readonly ClipboardHistory _history;
    private readonly Func<string, string?> _nameOf;
    private readonly Action<StatusMessage> _report;
    private readonly object _keepGate = new();
    private readonly Dispatcher _dispatcher;
    private volatile bool _disposed;
    private volatile bool _shares;
    private bool _keeps;
    private int _puts;
    private uint _shared;
    private uint _kept;
    private uint _cleared;
    private HwndSource? _window;
    private VirtualFiles? _offered;

    public WindowsClipboard(ClipboardSharing sharing, FileSharing files, ClipboardHistory history, Func<string, string?> nameOf,
        Action<StatusMessage> report)
    {
        _report = report;
        _sharing = sharing;
        _files = files;
        _history = history;
        _nameOf = nameOf;
        var started = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            started.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Clipboard" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = started.Task.Result;
        _dispatcher.Invoke(Listen);
    }

    public void Keep(bool keeps)
    {
        lock (_keepGate)
        {
            _keeps = keeps;
            if (!keeps) _history.Clear();
        }
    }

    public void Share(bool shares)
    {
        if (_shares == shares) return;
        _shares = shares;
        if (shares)
        {
            _sharing.Arrived += Arrive;
            _files.CopyArrived += Put;
            _files.CopyEnded += TakeOff;
            return;
        }
        _sharing.Arrived -= Arrive;
        _files.CopyArrived -= Put;
        _files.CopyEnded -= TakeOff;
        _files.Copied([]);
        _files.DropCopies();
        _dispatcher.BeginInvoke(() =>
        {
            try
            {
                Clear();
            }
            catch (ExternalException)
            {
                _report(new(MessageId.ClipboardFailed));
            }
        });
    }

    public void Copy(ClipboardEntry entry, Action copied) => Put(() =>
    {
        if (_history.Get(entry.Id) is null) return;
        Write(new DecodedContent(entry.Content), entry.IsReceived);
        AddToHistory(entry.Content, entry.Source, entry.IsReceived);
        copied();
    }, () => true);

    public void Dispose()
    {
        _disposed = true;
        Share(false);
        Keep(false);
        _dispatcher.BeginInvoke(() =>
        {
            if (_window is not null)
            {
                RemoveClipboardFormatListener(_window.Handle);
                _window.Dispose();
            }
            Dispatcher.ExitAllFrames();
        });
    }

    private void Listen()
    {
        _ = OleInitialize(0);
        _window = new(new HwndSourceParameters("LazyControlClipboard") { ParentWindow = MessageOnly, Width = 0, Height = 0 });
        _window.AddHook(OnMessage);
        if (!AddClipboardFormatListener(_window.Handle)) _report(new(MessageId.ClipboardFailed));
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != ClipboardUpdate) return IntPtr.Zero;
        var isShared = _shares && (_sharing.HasReceiver || _files.HasCopied);
        var isKept = Volatile.Read(ref _keeps);
        if (isShared || isKept) _ = RetryAsync(() => true, () => Read(isShared, isKept));
        return IntPtr.Zero;
    }

    private void Read(bool isShared, bool isKept)
    {
        var version = GetClipboardSequenceNumber();
        isShared &= _shares && version != _shared;
        isKept &= version != _kept;
        if (!isShared && !isKept) return;
        var mayShare = ClipboardFormats.MayShare(IsAvailable, ReadMark);
        var content = mayShare ? ReadContent() : null;
        IReadOnlyList<string> paths = isShared && mayShare && content is null && IsAvailable(DataFormats.FileDrop) ? (string[])ReadNow(DataFormats.FileDrop) : [];
        if (GetClipboardSequenceNumber() != version) throw new ExternalException("The clipboard changed while it was read.");
        if (isKept)
        {
            _kept = version;
            if (content is not null) AddToHistory(content, null, isReceived: false);
        }
        if (!isShared) return;
        _shared = version;
        _files.Copied(paths);
        if (!_shares) _files.Copied([]);
        else if (content is not null) _sharing.Copied(content);
    }

    private void AddToHistory(ClipboardContent content, string? source, bool isReceived)
    {
        lock (_keepGate)
            if (_keeps) _history.Add(content, source, isReceived);
    }

    private void Arrive(ClipboardContent content, string address)
    {
        var arrived = new DecodedContent(content);
        Put(() => Write(arrived, isReceived: true), () => _shares);
        _dispatcher.BeginInvoke(() =>
        {
            if (arrived.IsUsable) AddToHistory(content, _nameOf(address), isReceived: true);
        });
    }

    private void Put(RemoteFiles files) => Put(() => Write(files), () => _shares);

    private void Put(Action write, Func<bool> isWanted)
    {
        var put = Interlocked.Increment(ref _puts);
        _dispatcher.BeginInvoke(() =>
        {
            var version = GetClipboardSequenceNumber();
            return RetryAsync(() => isWanted() && put == Volatile.Read(ref _puts) && GetClipboardSequenceNumber() is var now && (now == version || now == _cleared), write);
        });
    }

    private void Write(RemoteFiles files)
    {
        if (!files.IsCurrent) return;
        var offered = new VirtualFiles(files);
        Marshal.ThrowExceptionForHR(OleSetClipboard(offered));
        _offered = offered;
    }

    private void TakeOff() => _dispatcher.BeginInvoke(() => RetryAsync(() => _offered is { IsOffered: false }, Clear));

    private void Clear()
    {
        if (_offered is not null && OleIsCurrentClipboard(_offered) == 0)
        {
            Marshal.ThrowExceptionForHR(OleSetClipboard(null));
            _cleared = GetClipboardSequenceNumber();
        }
        _offered = null;
    }

    private static bool IsAvailable(string format) => IsClipboardFormatAvailable(DataFormats.GetDataFormat(format).Id);

    private static byte[]? ReadMark(string format) => BytesOf(Clipboard.GetData(format));

    private static ClipboardContent? ReadContent()
    {
        if (IsAvailable(DataFormats.UnicodeText)) return ClipboardContent.OfText((string)ReadNow(DataFormats.UnicodeText));
        if (IsAvailable(Png) && BytesOf(ReadNow(Png)) is { } png && ClipboardContent.OfPicture(png) is { } picture) return picture;
        if (!IsAvailable(DataFormats.Bitmap) && !IsAvailable(DataFormats.Dib)) return null;
        var bitmap = Clipboard.GetImage() ?? throw new ExternalException("The picture could not be read.");
        return ClipboardContent.OfPicture(Encode(bitmap));
    }

    private static object ReadNow(string format) =>
        Clipboard.GetData(format) ?? throw new ExternalException("The clipboard could not be read.");

    private static void Write(DecodedContent decoded, bool isReceived)
    {
        if (!decoded.IsUsable) throw new InvalidDataException("The picture cannot be decoded.");
        var data = new DataObject();
        if (isReceived)
        {
            data.SetData(ClipboardFormats.Received, new MemoryStream([1]));
            data.SetData(ClipboardFormats.CloudUpload, new MemoryStream(new byte[sizeof(int)]));
        }
        if (decoded.Content.Text is { } text) data.SetText(text);
        else
        {
            data.SetImage(decoded.Picture!);
            data.SetData(Png, new MemoryStream(decoded.Content.Bytes));
        }
        Clipboard.SetDataObject(data, copy: true);
    }

    private static byte[] Encode(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static byte[]? BytesOf(object? value) => value switch
    {
        MemoryStream stream => stream.ToArray(),
        byte[] bytes => bytes,
        _ => null
    };

    private async Task RetryAsync(Func<bool> isCurrent, Action action)
    {
        for (var attempt = 1; !_disposed && isCurrent(); attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (ExternalException) when (attempt < Attempts)
            {
                await Task.Delay(RetryMs);
            }
            catch (Exception)
            {
                _report(new(MessageId.ClipboardFailed));
                return;
            }
        }
    }

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(nint reserved);

    [DllImport("ole32.dll")]
    private static extern int OleSetClipboard(System.Runtime.InteropServices.ComTypes.IDataObject? data);

    [DllImport("ole32.dll")]
    private static extern int OleIsCurrentClipboard(System.Runtime.InteropServices.ComTypes.IDataObject data);

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(int format);

    [DllImport("user32.dll")]
    private static extern bool AddClipboardFormatListener(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool RemoveClipboardFormatListener(IntPtr window);
}
