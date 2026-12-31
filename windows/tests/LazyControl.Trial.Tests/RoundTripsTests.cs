using LazyControl.Trial.Lan;

namespace LazyControl.Trial.Tests;

public sealed class RoundTripsTests
{
    [Fact]
    public void CountsLostOnesAsTheSlowest()
    {
        var trips = new RoundTrips(Enumerable.Range(1, 190).Reverse().Select(Ms).Concat(new TimeSpan?[10]));
        Assert.Equal((200, 10, Ms(100), Ms(190)), (trips.Sent, trips.Lost, trips.Half, trips.Most));
        Assert.Equal("half 100.0 ms, 95 % 190.0 ms, lost 10 of 200", trips.ToString());
    }

    [Fact]
    public void ElevenLostOf200HaveNoValueFor95Percent()
    {
        var trips = new RoundTrips(Enumerable.Range(1, 189).Select(Ms).Concat(new TimeSpan?[11]));
        Assert.Null(trips.Most);
        Assert.False(trips.IsWithin(null, TimeSpan.FromHours(1)));
        Assert.Equal("half 100.0 ms, 95 % lost, lost 11 of 200", trips.ToString());
    }

    [Fact]
    public void WithoutAnyTripThereIsNoValue()
    {
        var trips = new RoundTrips([]);
        Assert.Equal((0, 0, null, null), (trips.Sent, trips.Lost, trips.Half, trips.Most));
    }

    [Fact]
    public void SubtractsTheCableButNeverBelowZero()
    {
        var trips = new RoundTrips([Ms(3), null, Ms(10), Ms(8)]).Without(TimeSpan.FromMilliseconds(5));
        Assert.Equal((4, 1, Ms(3)), (trips.Sent, trips.Lost, trips.Half));
        Assert.Equal(Ms(0), new RoundTrips([Ms(3)]).Without(TimeSpan.FromMilliseconds(5)).Half);
    }

    [Theory]
    [InlineData(59, 119, true)]
    [InlineData(60, 119, false)]
    [InlineData(59, 120, false)]
    public void PassesOnlyUnderBothLimits(int half, int most, bool passes) =>
        Assert.Equal(passes, new RoundTrips([Ms(half), Ms(most)]).IsWithin(TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(120)));

    private static TimeSpan? Ms(int time) => TimeSpan.FromMilliseconds(time);
}
