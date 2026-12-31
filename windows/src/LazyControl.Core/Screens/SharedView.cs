namespace LazyControl.Core;

public sealed record CaptureItem(string Id, string Name, int Width, int Height)
{
    public override string ToString() => $"{Width}x{Height}";
}

public interface IScreenCapture
{
    IReadOnlyList<CaptureItem> List(SourceKind kind);
    void Start(SharedView view);
}

public sealed class SharedView
{
    private readonly WatchRequest _request;
    private readonly object _gate;
    private readonly IScreenPort _port;
    private readonly PcOutbox _answers;
    private readonly PcOutbox _pictures;
    private readonly TimeProvider _clock;
    private readonly Action _changed;
    private readonly FramePace _pace;
    private readonly CancellationTokenSource _ended = new();
    private ViewState? _captured;
    private ViewState? _reported;
    private IDisposable? _hold;
    private bool _isLocked;
    private bool _isOpen;
    private int _start;

    internal SharedView(string address, WatchRequest request, SourceKind kind, string source, bool mayRestore, object gate, IScreenPort port,
        PcOutbox answers, PcOutbox pictures, TimeProvider clock, Action changed)
    {
        Address = address;
        Kind = kind;
        Source = source;
        Restore = mayRestore && request.Restore;
        _request = request;
        _gate = gate;
        _port = port;
        _answers = answers;
        _pictures = pictures;
        _clock = clock;
        _changed = changed;
        _pace = new(request.Rate, request.Bits);
    }

    public string Address { get; }
    public SourceKind Kind { get; }
    public string Source { get; }
    public bool Restore { get; }
    public int MaxWidth => _request.Width;
    public int MaxHeight => _request.Height;
    public CancellationToken Ended => _ended.Token;
    internal uint Number => _request.View;
    internal bool IsEnded { get; private set; }
    private bool IsSending => !IsEnded && _isOpen && _reported is { Status: ViewStatus.Live };
    private double Now => _clock.GetElapsedTime(0).TotalMilliseconds;

    public void Show(int width, int height, bool isSoftware)
    {
        if (!_request.Allows(width, height)) throw new ArgumentOutOfRangeException(nameof(width), "The picture is larger than the other PC allows.");
        Capture(new(Number, ViewStatus.Live, width, height, isSoftware));
    }

    public void Pause(ViewReason reason) => Capture(new(Number, ViewStatus.Paused, Reason: reason));

    public void End(ViewReason reason)
    {
        lock (_gate)
            if (!Close(reason)) return;
        Finish();
        _changed();
    }

    public NextPicture? Next(bool hasChanged)
    {
        lock (_gate) return IsSending ? _pace.Next(Now, hasChanged) : null;
    }

    public bool Send(NextPicture picture, byte[] content)
    {
        lock (_gate)
        {
            if (!IsSending || !_pace.Sent(picture.Number, content.Length, Now)) return false;
            var start = _start;
            _ = _pictures.Post(PcMessageType.Frame, ScreenMessage.Write(new ScreenFrame(Number, picture.Number, picture.IsAlone, content)),
                () => IsStillSending(start, picture.Number));
            return true;
        }
    }

    internal void SetLocked(bool isLocked)
    {
        _isLocked = isLocked;
        Report();
    }

    internal void SetOpen(bool isOpen)
    {
        _isOpen = isOpen;
        _start++;
        _pace.StartConnection();
    }

    internal void Shown(uint number) => _pace.Shown(number, Now);

    internal void Ask() => _pace.Ask(Now);

    internal bool Close(ViewReason? reason)
    {
        if (IsEnded) return false;
        IsEnded = true;
        if (reason is not null) Post(new(Number, ViewStatus.Ended, Reason: reason));
        _hold?.Dispose();
        return true;
    }

    internal void Finish() => _ended.Cancel();

    private bool IsStillSending(int start, uint number)
    {
        lock (_gate)
        {
            if (IsSending && _start == start) return true;
            _pace.Drop(number);
            return false;
        }
    }

    private void Capture(ViewState state)
    {
        lock (_gate)
        {
            _captured = state;
            Report();
        }
    }

    private void Report()
    {
        var state = _isLocked ? new(Number, ViewStatus.Paused, Reason: ViewReason.Locked) : _captured;
        if (IsEnded || state is null || state == _reported) return;
        _reported = state;
        _start++;
        _hold ??= _port.HoldScreen(Address);
        if (state.Status == ViewStatus.Live) _pace.StartAlone();
        Post(state);
    }

    private void Post(ViewState state) => _ = _answers.Post(PcMessageType.WatchState, ScreenMessage.Write(state));
}
