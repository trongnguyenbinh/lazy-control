namespace LazyControl.Core;

public delegate Task<bool> SendMessage(PcMessageType type, byte[] content);

internal sealed class MessagePump(object gate, Func<(PcMessageType Type, byte[] Content)?> next, Func<SendMessage?> send)
{
    private bool _isRunning;

    public void Run()
    {
        lock (gate)
        {
            if (_isRunning) return;
            _isRunning = true;
        }
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        while (true)
        {
            Task<bool> sending;
            lock (gate)
            {
                if (send() is not { } sendNow || next() is not { } message)
                {
                    _isRunning = false;
                    return;
                }
                sending = sendNow(message.Type, message.Content);
            }
            await ((Task)sending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
