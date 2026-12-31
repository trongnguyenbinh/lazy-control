namespace LazyControl.Core;

public sealed class CableWatch(Func<IReadOnlyList<NetworkAdapter>?> read)
{
    private int _checking;
    private volatile bool _isDisabled;

    public bool IsDisabled => _isDisabled;

    public event Action? Changed;

    public void Check()
    {
        if (Interlocked.Exchange(ref _checking, 1) == 1) return;
        try
        {
            if (read() is not { } adapters) return;
            var isDisabled = adapters.Any(adapter => adapter.IsDisabledCable);
            if (isDisabled == _isDisabled) return;
            _isDisabled = isDisabled;
            Changed?.Invoke();
        }
        finally
        {
            Volatile.Write(ref _checking, 0);
        }
    }
}
