namespace LazyControl.Core;

internal sealed class PcOutbox(IPcPort port, string address)
{
    private const int MaxWaiting = 64;
    private readonly object _gate = new();
    private Task _last = Task.CompletedTask;
    private int _waiting;
    private byte[]? _state;
    private volatile bool _closed;

    public Task<bool> Post<T>(PcMessageType type, T content) => Post(type, PcJson.Write(content));

    public Task<bool> Post(PcMessageType type, byte[] content) => Post(type, content, () => true);

    public Task<bool> Post(PcMessageType type, byte[] content, Func<bool> isWanted)
    {
        lock (_gate)
        {
            if (_waiting >= MaxWaiting) return Task.FromResult(false);
            _waiting++;
            return Append(type, () =>
            {
                _waiting--;
                return content;
            }, isWanted);
        }
    }

    public void PostState(PcMessageType type, byte[] state)
    {
        lock (_gate)
        {
            var isWaiting = _state is not null;
            _state = state;
            if (!isWaiting) _ = Append(type, TakeState, () => true);
        }
    }

    public void Close() => _closed = true;

    private byte[] TakeState()
    {
        var state = _state!;
        _state = null;
        return state;
    }

    private Task<bool> Append(PcMessageType type, Func<byte[]> take, Func<bool> isWanted)
    {
        var sending = SendAfterAsync(_last, type, take, isWanted);
        _last = sending;
        return sending;
    }

    private async Task<bool> SendAfterAsync(Task previous, PcMessageType type, Func<byte[]> take, Func<bool> isWanted)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.SuppressThrowing);
        byte[] content;
        lock (_gate) content = take();
        if (_closed || !isWanted()) return false;
        try
        {
            await port.SendAsync(address, type, content).ConfigureAwait(false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
