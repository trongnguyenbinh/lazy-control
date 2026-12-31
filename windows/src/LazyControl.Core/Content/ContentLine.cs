namespace LazyControl.Core;

internal sealed class ContentTerm(int look)
{
    private readonly CancellationTokenSource _ended = new();

    public int Look => look;
    public CancellationToken Ended => _ended.Token;

    public void End() => _ended.Cancel();
}

internal sealed class ContentLine(int steadyMs) : IDisposable
{
    private readonly object _gate = new();
    private readonly object _notify = new();
    private readonly SemaphoreSlim _sending = new(1, 1);
    private TaskCompletionSource<ContentTerm> _term = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private PcChannel? _channel;
    private ContentRequests _requests = new();
    private int _look;
    private bool _isOpen;
    private bool _isDisposed;

    public Task<ContentTerm> TermAsync()
    {
        lock (_gate) return _term.Task;
    }

    public ContentTerm? Begin(int look)
    {
        lock (_gate)
        {
            _look = look;
            return Renew();
        }
    }

    public void SetOpen(bool isOpen)
    {
        ContentTerm? before;
        lock (_gate)
        {
            if (_isOpen == isOpen) return;
            _isOpen = isOpen;
            before = Renew();
        }
        before?.End();
    }

    public async Task<ContentTerm?> TermOfAsync(int look, CancellationToken cancellationToken)
    {
        Task<ContentTerm> term;
        lock (_gate)
        {
            if (LookNumber.EffectOf(_look, _isOpen, look) == LookEffect.Refuses) return null;
            term = _term.Task;
        }
        return await term.WaitAsync(cancellationToken).ConfigureAwait(false) is var present && present.Look == look ? present : null;
    }

    public async Task SendAsync(PcMessageType type, ReadOnlyMemory<byte> content)
    {
        await _sending.WaitAsync().ConfigureAwait(false);
        try
        {
            PcChannel channel;
            lock (_gate)
            {
                channel = _channel ?? throw new IOException("The connection for the content is not open.");
                _requests.Add(new(type, content.ToArray()));
            }
            await channel.SendAsync(type, content, CancellationToken.None).ConfigureAwait(false);
        }
        catch (ObjectDisposedException error)
        {
            throw new IOException("The connection for the content ended.", error);
        }
        finally
        {
            _sending.Release();
        }
    }

    public async Task<LineEnd> RunAsync(PcChannel channel, ContentTerm term, Action<bool> changed, Action<PcMessage> dispatch)
    {
        var since = Environment.TickCount64;
        await using var closing = term.Ended.Register(channel.Dispose).ConfigureAwait(false);
        try
        {
            lock (_notify)
            {
                if (!Attach(channel, term)) return LineEnd.NoFault;
                changed(true);
            }
            while (true)
            {
                var message = await channel.ReceiveAsync(term.Ended).ConfigureAwait(false);
                lock (_gate)
                {
                    if (_channel != channel) break;
                    _requests.Answer(message);
                }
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
        if (Environment.TickCount64 - since >= steadyMs) return LineEnd.BrokenLate;
        return term.Ended.IsCancellationRequested ? LineEnd.NoFault : LineEnd.BrokenEarly;
    }

    public void Dispose()
    {
        ContentTerm? before;
        lock (_gate)
        {
            _isDisposed = true;
            before = Renew();
        }
        before?.End();
    }

    private ContentTerm? Renew()
    {
        var before = _term.Task.IsCompletedSuccessfully ? _term.Task.Result : null;
        if (before is not null) _term = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_look != 0 && _isOpen && !_isDisposed) _term.SetResult(new(_look));
        return before;
    }

    private bool Attach(PcChannel channel, ContentTerm term)
    {
        PcChannel? replaced;
        lock (_gate)
        {
            if (!_term.Task.IsCompletedSuccessfully || _term.Task.Result != term) return false;
            (replaced, _channel) = (_channel, channel);
            _requests = new();
        }
        replaced?.Dispose();
        return true;
    }
}
