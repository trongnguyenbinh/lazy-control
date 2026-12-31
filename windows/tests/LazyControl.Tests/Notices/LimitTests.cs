using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Notices;

public sealed class LimitTests
{
    private readonly ManualClock _clock = new();

    [Fact]
    public void ARateLimitCountsWithinItsSpan()
    {
        var limit = new RateLimit(2, TimeSpan.FromSeconds(10), _clock);
        Assert.True(limit.TryCount());
        _clock.Advance(4);
        Assert.True(limit.TryCount());
        Assert.False(limit.TryCount());
        Assert.Equal(TimeSpan.FromSeconds(6), limit.Wait);
        _clock.Advance(6);
        Assert.Equal(TimeSpan.Zero, limit.Wait);
        Assert.True(limit.TryCount());
        Assert.False(limit.TryCount());
    }

    [Fact]
    public void AThrottleRunsAtOnceAndJoinsWhatFollows()
    {
        var runs = 0;
        using var throttle = new Throttle(TimeSpan.FromMilliseconds(250), _clock, () => runs++);
        throttle.Raise();
        Assert.Equal(1, runs);
        for (var i = 0; i < 20; i++) throttle.Raise();
        Assert.Equal(1, runs);
        _clock.Advance(0.25);
        Assert.Equal(2, runs);
        _clock.Advance(5);
        Assert.Equal(2, runs);
        throttle.Raise();
        Assert.Equal(3, runs);
        throttle.Raise();
        throttle.Dispose();
        _clock.Advance(1);
        Assert.Equal(3, runs);
    }

    [Fact]
    public void AnEchoIsKnownForOneMinute()
    {
        var echoes = new EchoGuard(_clock);
        echoes.Remember("Lan", "Hello");
        echoes.Remember(null, null);
        Assert.True(echoes.Has("Lan", "Hello"));
        Assert.False(echoes.Has("Lan", "Hello!"));
        Assert.False(echoes.Has("LanH", "ello"));
        Assert.False(echoes.Has("Lan", null));
        Assert.False(echoes.Has(null, null));
        _clock.Advance(59);
        Assert.True(echoes.Has("Lan", "Hello"));
        _clock.Advance(2);
        Assert.False(echoes.Has("Lan", "Hello"));
    }
}
