namespace LazyControl.Core;

public sealed record CountdownInfo(CountdownKind Kind, string PcName, int SecondsLeft);

internal sealed class PowerCountdown(CountdownKind kind, string address, string pcName, int request, PcOutbox outbox, TimeProvider clock)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(5);
    private long _startedAt = clock.GetTimestamp();
    private long _tickedAt;
    private ITimer? _timer;

    public CountdownKind Kind => kind;
    public string Address => address;
    public bool IsEnding { get; private set; }
    public bool IsOver => Elapsed >= Limit;
    public bool HasGap => clock.GetElapsedTime(_tickedAt) > LongestGap;
    public CountdownInfo Info => new(kind, pcName, (int)Math.Ceiling(Math.Clamp((Limit - Elapsed).TotalSeconds, 0, Limit.TotalSeconds)));
    private TimeSpan Elapsed => clock.GetElapsedTime(_startedAt);

    public bool IsFrom(PcOutbox sender) => sender == outbox;

    public bool IsFrom(PcOutbox sender, int command) => sender == outbox && command == request;

    public void Start(Action tick)
    {
        _startedAt = _tickedAt = clock.GetTimestamp();
        _timer = clock.CreateTimer(_ => tick(), null, Second, Timeout.InfiniteTimeSpan);
    }

    public void WaitForNextSecond()
    {
        _tickedAt = clock.GetTimestamp();
        _timer?.Change(Second - TimeSpan.FromTicks(Elapsed.Ticks % Second.Ticks), Timeout.InfiniteTimeSpan);
    }

    public Task<bool> SendEnding()
    {
        Stop();
        IsEnding = true;
        _tickedAt = clock.GetTimestamp();
        return Reply(ManageResult.Ending);
    }

    public void Stop() => _timer?.Dispose();

    public Task<bool> Reply(ManageResult result, ManageReason? reason = null) =>
        outbox.Post(PcMessageType.ManageReply, new ManageReply(request, result, reason));
}
