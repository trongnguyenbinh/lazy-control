namespace LazyControl.Core;

internal sealed class MessageNotTakenException(bool isMouseOnly) : IOException("The other device does not take this message now.")
{
    public bool IsMouseOnly => isMouseOnly;
}

internal sealed class PcSession(RemoteDevice device, DeviceKind kind, string token, bool isOwn, PcChannel control, Action<string, PcMessage> dispatch, int screenIdleMs, int screenSteadyMs, int contentSteadyMs)
    : IDisposable
{
    private const int IdleTickMs = 1000, IdleAliveMs = 5000, IdleLimitMs = 15_000;
    private const int ControlTickMs = 50, ControlAliveMs = 180, ControlLimitMs = 1000;
    private readonly CancellationTokenSource _ended = new();
    private readonly SemaphoreSlim _wake = new(0);
    private readonly TaskCompletionSource<PcChannel> _attached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task _alive = Task.CompletedTask;
    private readonly object _gate = new();
    private int _controls;
    private TaskCompletionSource _filesOn = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private PcChannel? _files;
    private FileLink? _link;
    private volatile PhoneControl? _phone;
    private volatile bool _takesClipboard;
    private long _countFrom = Environment.TickCount64;

    public RemoteDevice Device => device;
    public ScreenLine Screen { get; } = new(isOwn, screenIdleMs, screenSteadyMs);
    public ContentLine Content { get; } = new(contentSteadyMs);
    public DeviceKind Kind => kind;
    public string Token => token;
    public bool IsOwn => isOwn;
    public bool IsRunning { get; set; }
    public bool HasData => _attached.Task.IsCompleted;
    public CancellationToken Ended => _ended.Token;
    private bool InControl => Volatile.Read(ref _controls) > 0;

    public bool TryAttach(PcChannel data) => _attached.TrySetResult(data);

    public Task SendAsync(PcMessageType type, ReadOnlyMemory<byte> content)
    {
        if (!Takes(type, content)) return Task.FromException(new MessageNotTakenException(_phone is { IsMouseOnly: true }));
        if (type is PcMessageType.Frame or PcMessageType.FrameShown or PcMessageType.FrameAsk) return Screen.SendAsync(type, content);
        if (type == PcMessageType.ContentOn) return SendLookAsync(content);
        if (type is >= PcMessageType.ContentAsk and <= PcMessageType.ContentDone) return Content.SendAsync(type, content);
        if (type is not (PcMessageType.Text or PcMessageType.Picture or PcMessageType.Image)) return SendAsync(control, type, content);
        return _attached.Task.IsCompletedSuccessfully
            ? SendAsync(_attached.Task.Result, type, content)
            : Task.FromException(new IOException("The data connection is not ready."));
    }

    private async Task SendLookAsync(ReadOnlyMemory<byte> content)
    {
        var before = Content.Begin(ContentMessage.LookOf(content.ToArray()));
        try
        {
            await SendAsync(control, PcMessageType.ContentOn, content).ConfigureAwait(false);
        }
        finally
        {
            before?.End();
        }
    }

    private async Task SendAsync(PcChannel channel, PcMessageType type, ReadOnlyMemory<byte> content)
    {
        try
        {
            await channel.SendAsync(type, content, _ended.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error)
        {
            throw new IOException("The connection to the other device ended.", error);
        }
    }

    private bool Takes(PcMessageType type, ReadOnlyMemory<byte> content) => type switch
    {
        PcMessageType.Write => _phone is { CanType: true } && InControl,
        PcMessageType.Enter => kind != DeviceKind.Phone || _phone is { IsReady: true },
        PcMessageType.Text or PcMessageType.Picture => kind != DeviceKind.Phone || _takesClipboard,
        PcMessageType.ClipboardOn or PcMessageType.ControlState
            or >= PcMessageType.ContentState and <= PcMessageType.ContentDone => kind == DeviceKind.Phone,
        _ => kind != DeviceKind.Phone || !new PcMessage(type, type == PcMessageType.Offer ? content.ToArray() : []).IsOnlyForPcs
    };

    public void SetControl(bool active)
    {
        Interlocked.Exchange(ref _countFrom, Environment.TickCount64);
        lock (_gate)
        {
            _controls = Math.Max(0, _controls + (active ? 1 : -1));
            if (_link is not null) _link.InControl = InControl;
        }
        _wake.Release();
    }

    public Task FilesOnAsync()
    {
        lock (_gate) return _filesOn.Task;
    }

    public void SetFiles(bool on)
    {
        PcChannel? closed = null;
        lock (_gate)
        {
            if (on) _filesOn.TrySetResult();
            else if (_filesOn.Task.IsCompleted)
            {
                _filesOn = new(TaskCreationOptions.RunContinuationsAsynchronously);
                closed = _files;
            }
        }
        closed?.Dispose();
    }

    public async Task RunFilesAsync(PcChannel files, Func<Func<PcMessage, Task>, FileLink> open)
    {
        lock (_gate)
        {
            if (_files is not null || !_filesOn.Task.IsCompleted || _ended.IsCancellationRequested) return;
            _files = files;
        }
        using var link = open(message => SendAsync(files, message.Type, message.Content));
        link.Broken += files.Dispose;
        lock (_gate)
        {
            _link = link;
            link.InControl = InControl;
        }
        try
        {
            while (true) link.Handle(await files.ReceiveAsync(_ended.Token).ConfigureAwait(false));
        }
        catch (InvalidDataException error)
        {
            link.Close(error);
        }
        finally
        {
            lock (_gate) (_files, _link) = (null, null);
        }
    }

    public async Task RunAsync()
    {
        await Task.WhenAny(ReadControlAsync(), ReadDataAsync(), WatchAsync()).ConfigureAwait(false);
        Dispose();
    }

    public void Dispose()
    {
        _ended.Cancel();
        control.Dispose();
        Screen.Dispose();
        Content.Dispose();
        lock (_gate) _files?.Dispose();
        if (!_attached.TrySetCanceled() && _attached.Task.IsCompletedSuccessfully) _attached.Task.Result.Dispose();
    }

    private async Task ReadControlAsync()
    {
        while (true)
        {
            var message = await control.ReceiveAsync(_ended.Token).ConfigureAwait(false);
            if (message.Type is >= PcMessageType.TerminalState and <= PcMessageType.TerminalReply) continue;
            if (message.Type is not (>= PcMessageType.Alive and <= PcMessageType.Place or >= PcMessageType.FilesOn and <= PcMessageType.OfferState
                or >= PcMessageType.ManageState and <= PcMessageType.ImageAsk
                or >= PcMessageType.Share and <= PcMessageType.WatchEnd or PcMessageType.Point
                or PcMessageType.ContentState or PcMessageType.ContentOn)) return;
            if (message.Type != PcMessageType.Alive) Dispatch(message);
        }
    }

    private async Task ReadDataAsync()
    {
        var data = await _attached.Task.ConfigureAwait(false);
        while (true)
        {
            var message = await data.ReceiveAsync(_ended.Token).ConfigureAwait(false);
            if (message.Type is not (PcMessageType.Text or PcMessageType.Picture or PcMessageType.Image)) return;
            Dispatch(message);
        }
    }

    private void Dispatch(PcMessage message)
    {
        if (message.Type is PcMessageType.Write or PcMessageType.ControlState or PcMessageType.ClipboardOn or PcMessageType.ContentState && kind != DeviceKind.Phone) return;
        if (message.Type == PcMessageType.ContentOn) return;
        if (message.Type == PcMessageType.ContentState) Content.SetOpen(message.AsContentState.IsOpen);
        if (message.Type == PcMessageType.ControlState) _phone = message.AsControlState;
        if (message.Type == PcMessageType.ClipboardOn) _takesClipboard = message.AsFlag;
        if (kind != DeviceKind.Phone || !message.IsOnlyForPcs) dispatch(device.Address, message);
    }

    private async Task WatchAsync()
    {
        while (true)
        {
            var isWoken = await _wake.WaitAsync(InControl ? ControlTickMs : IdleTickMs, _ended.Token).ConfigureAwait(false);
            var now = Environment.TickCount64;
            var heard = Math.Max(control.LastReceived, Interlocked.Read(ref _countFrom));
            if (now - heard > (InControl ? ControlLimitMs : IdleLimitMs)) return;
            if (_alive.IsCompleted && (isWoken || now - control.LastSent >= (InControl ? ControlAliveMs : IdleAliveMs)))
                _alive = SendAliveAsync();
        }
    }

    private async Task SendAliveAsync()
    {
        try
        {
            await control.SendAsync(PcMessageType.Alive, default, _ended.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            await _ended.CancelAsync().ConfigureAwait(false);
        }
    }
}
