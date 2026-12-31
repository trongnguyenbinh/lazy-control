namespace LazyControl.Core;

internal sealed class FilePaste(int number, RemoteFiles files, Action<FilePaste, FileExchangeState> finished)
    : FileExchange(number, files.Address, files.Id, files.Name, files.Count)
{
    private readonly CancellationTokenSource _stop = new();
    private long _done;
    private long _lastRead = Environment.TickCount64;

    public CancellationToken Stopped => _stop.Token;
    public TimeSpan Idle => TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref _lastRead));
    public bool IsComplete => Interlocked.Read(ref _done) >= files.TotalSize;
    public override bool PausedHere => false;

    public override FileExchangeInfo Info => Describe(true, End ?? FileExchangeState.Running,
        Math.Min(Interlocked.Read(ref _done), files.TotalSize), files.TotalSize, null, [], 0) with { CanPause = false };

    public override void Pause(bool paused, bool isHere) { }

    public void Read(int length)
    {
        Interlocked.Add(ref _done, length);
        Interlocked.Exchange(ref _lastRead, Environment.TickCount64);
    }

    public void Finish(bool succeeded) =>
        finished(this, succeeded ? FileExchangeState.Done : FileExchangeState.Failed);

    public void Stop() => _stop.CancelAsync();

    public void ThrowIfStopped()
    {
        if (_stop.IsCancellationRequested) throw new IOException("The paste was cancelled.");
    }
}
