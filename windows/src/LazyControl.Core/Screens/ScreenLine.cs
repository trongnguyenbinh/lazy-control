namespace LazyControl.Core;

internal enum LineEnd { NoFault, BrokenEarly, BrokenLate }

internal sealed class ScreenLine(bool closesWhenIdle, int idleMs, int steadyMs) : IDisposable
{
    private readonly object _gate = new();
    private readonly object _notify = new();
    private readonly CancellationTokenSource _ended = new();
    private TaskCompletionSource _wanted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private PcChannel? _channel;
    private PcChannel? _idle;
    private int _holds;
    private int _releases;

    public bool IsWanted
    {
        get
        {
            lock (_gate) return _holds > 0;
        }
    }

    public Task WantedAsync()
    {
        lock (_gate) return _wanted.Task;
    }

    public IDisposable Hold()
    {
        lock (_gate)
        {
            _holds++;
            _wanted.TrySetResult();
        }
        return new HeldLine(this);
    }

    public Task SendAsync(PcMessageType type, ReadOnlyMemory<byte> content)
    {
        PcChannel? channel;
        lock (_gate) channel = _channel;
        return channel?.SendAsync(type, content, _ended.Token) ?? Task.FromException(new IOException("The connection for pictures is not open."));
    }

    public async Task<LineEnd> RunAsync(PcChannel channel, Action<bool> changed, Action<PcMessage> dispatch)
    {
        var since = Environment.TickCount64;
        try
        {
            lock (_notify)
            {
                if (!Attach(channel)) return LineEnd.NoFault;
                changed(true);
            }
            while (true)
            {
                var message = await channel.ReceiveAsync(_ended.Token).ConfigureAwait(false);
                if (message.Type is not (>= PcMessageType.Frame and <= PcMessageType.FrameAsk)) break;
                dispatch(message);
            }
        }
        catch (Exception)
        {
            channel.Dispose();
        }
        channel.Dispose();
        lock (_notify)
        {
            lock (_gate)
            {
                if (_channel != channel) return LineEnd.NoFault;
                _channel = null;
            }
            changed(false);
        }
        if (!IsWanted || Volatile.Read(ref _idle) == channel) return LineEnd.NoFault;
        return Environment.TickCount64 - since >= steadyMs ? LineEnd.BrokenLate : LineEnd.BrokenEarly;
    }

    public void Dispose()
    {
        _ended.Cancel();
        lock (_gate) _channel?.Dispose();
    }

    private bool Attach(PcChannel channel)
    {
        PcChannel? replaced;
        int release;
        bool isIdle;
        lock (_gate)
        {
            if (_ended.IsCancellationRequested) return false;
            (replaced, _channel) = (_channel, channel);
            (release, isIdle) = (_releases, _holds == 0);
        }
        replaced?.Dispose();
        if (closesWhenIdle && isIdle) _ = CloseIdleAsync(release);
        return true;
    }

    private void Release()
    {
        int release;
        lock (_gate)
        {
            if (--_holds > 0) return;
            release = ++_releases;
            _wanted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        if (closesWhenIdle) _ = CloseIdleAsync(release);
    }

    private async Task CloseIdleAsync(int release)
    {
        await Task.Delay(idleMs, _ended.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        lock (_gate)
        {
            if (_holds > 0 || _releases != release || _channel is null) return;
            _idle = _channel;
            _channel.Dispose();
        }
    }

    private sealed class HeldLine(ScreenLine line) : IDisposable
    {
        private ScreenLine? _line = line;

        public void Dispose() => Interlocked.Exchange(ref _line, null)?.Release();
    }
}
