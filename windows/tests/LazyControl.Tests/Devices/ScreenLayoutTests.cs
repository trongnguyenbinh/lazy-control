using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class ScreenLayoutTests
{
    private static readonly ScreenLayout Two = new(
    [
        new("A", 0, 0, 1920, 1080),
        new("B", 1920, 0, 3840, 1080)
    ]);

    [Fact]
    public void Crossing_between_monitors_is_not_an_edge() => Assert.Null(Two.HitAt(1925, 500));

    [Theory]
    [InlineData(-7, 540, "A", ScreenEdge.Left, 7)]
    [InlineData(3845, 540, "B", ScreenEdge.Right, 6)]
    [InlineData(2500, -4, "B", ScreenEdge.Top, 4)]
    [InlineData(100, 1085, "A", ScreenEdge.Bottom, 6)]
    public void Overshoot_names_the_monitor_and_edge(int x, int y, string monitor, ScreenEdge edge, int overshoot)
    {
        var hit = Two.HitAt(x, y);

        Assert.NotNull(hit);
        Assert.Equal((monitor, edge, overshoot), (hit.Value.Monitor, hit.Value.Edge, hit.Value.Overshoot));
    }

    [Fact]
    public void Shared_borders_are_not_outer_edges()
    {
        Assert.False(Two.IsOuter("A", ScreenEdge.Right));
        Assert.True(Two.IsOuter("A", ScreenEdge.Left));
    }

    [Theory]
    [InlineData(3840, 540, "B:Right")]
    [InlineData(3805, 540, "B:Right")]
    [InlineData(3790, 540, "")]
    [InlineData(3839, 5, "B:Right,B:Top")]
    [InlineData(-3, 1070, "A:Left,A:Bottom")]
    public void Near_edges_are_listed_with_the_nearest_first(int x, int y, string expected) =>
        Assert.Equal(expected, string.Join(",", Two.EdgesNear(x, y, 40).Select(near => $"{near.Monitor}:{near.Edge}")));

    [Theory]
    [InlineData(ScreenEdge.Left, 1920, 0, 1924, 1080)]
    [InlineData(ScreenEdge.Right, 3836, 0, 3840, 1080)]
    [InlineData(ScreenEdge.Top, 1920, 0, 3840, 4)]
    [InlineData(ScreenEdge.Bottom, 1920, 1076, 3840, 1080)]
    public void A_strip_lies_inside_the_edge(ScreenEdge edge, int left, int top, int right, int bottom)
    {
        Assert.Equal(new ScreenRect("B", left, top, right, bottom), Two.StripOn("B", edge, 4));
        Assert.Null(Two.StripOn("missing", edge, 4));
    }

    [Fact]
    public void Return_point_is_just_inside_the_edge()
    {
        Assert.Equal((3836, 539), Two.PointOn("B", ScreenEdge.Right, 0.5));
        Assert.Null(Two.PointOn("missing", ScreenEdge.Right, 0.5));
    }

    [Fact]
    public void Push_needs_the_threshold_within_the_window()
    {
        var push = new EdgePush();
        var hit = new EdgeHit("A", ScreenEdge.Left, 0.5, 8);

        Assert.False(push.Feed(hit, 0));
        Assert.True(push.Feed(hit, 10));
        Assert.False(push.Feed(hit, 20));
        Assert.False(push.Feed(hit, 5000));
    }
}
