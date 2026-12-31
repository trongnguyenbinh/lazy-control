using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class PointerModelTests
{
    private static PointerModel Entered(ScreenEdge side, double returnMargin = 0.04)
    {
        var model = new PointerModel(side, 1000, 800, 2.4, returnMargin);
        model.Enter(0.5, 0);
        return model;
    }

    [Theory]
    [InlineData(ScreenEdge.Right, -32767, -32767, 20, 400)]
    [InlineData(ScreenEdge.Left, 32767, -32767, -20, 400)]
    [InlineData(ScreenEdge.Bottom, -32767, -32767, 500, 16)]
    [InlineData(ScreenEdge.Top, -32767, 32767, 500, -16)]
    public void Enter_pins_a_corner_then_moves_to_the_entry_point(ScreenEdge side, int pinX, int pinY, int dx, int dy)
    {
        var steps = new PointerModel(side, 1000, 800, 2.4, 0.04).Enter(0.5, 0);

        Assert.Equal((pinX, pinY), (steps[0].Dx, steps[0].Dy));
        Assert.Equal((dx, dy), (steps[1].Dx, steps[1].Dy));
    }

    [Theory]
    [InlineData(ScreenEdge.Right, -10, 0)]
    [InlineData(ScreenEdge.Left, 10, 0)]
    [InlineData(ScreenEdge.Bottom, 0, -10)]
    [InlineData(ScreenEdge.Top, 0, 10)]
    public void Pushing_back_past_the_edge_returns(ScreenEdge side, int dx, int dy)
    {
        var model = Entered(side);
        var returned = false;
        for (var i = 0; i < 20 && !returned; i++) returned = model.Move(dx, dy, 5000 + i * 10);

        Assert.True(returned);
    }

    [Theory]
    [InlineData(ScreenEdge.Right, -1, 0, 48)]
    [InlineData(ScreenEdge.Left, 1, 0, 48)]
    [InlineData(ScreenEdge.Bottom, 0, -1, 38)]
    [InlineData(ScreenEdge.Top, 0, 1, 38)]
    public void Amplified_entry_move_does_not_return_early(ScreenEdge side, int dx, int dy, int realDistance)
    {
        var model = Entered(side, returnMargin: 0);
        for (var i = 0; i < realDistance; i++) Assert.False(model.Move(dx, dy, 5000 + i * 10));
    }

    [Fact]
    public void Nothing_returns_right_after_entering()
    {
        var model = Entered(ScreenEdge.Right);

        Assert.False(model.Move(-500, 0, 100));
    }

    [Fact]
    public void Slow_touches_of_the_edge_do_not_add_up()
    {
        var model = Entered(ScreenEdge.Right);
        for (var i = 0; i < 50; i++) Assert.False(model.Move(-30, 0, 5000 + i * 1000));
    }

    [Theory]
    [InlineData(ScreenEdge.Left)]
    [InlineData(ScreenEdge.Top)]
    [InlineData(ScreenEdge.Right)]
    [InlineData(ScreenEdge.Bottom)]
    public void Never_returns_while_an_accelerated_cursor_is_still_inside(ScreenEdge side)
    {
        var random = new Random(20261228);
        for (var run = 0; run < 200; run++)
        {
            var model = Entered(side);
            var horizontal = side is ScreenEdge.Left or ScreenEdge.Right;
            var depth = horizontal ? 1000.0 : 800.0;
            var real = Math.Round(depth * 0.02);
            for (var i = 0; i < 500; i++)
            {
                var toward = random.Next(-40, 41);
                var gain = 1 + random.NextDouble() * 1.4;
                real = Math.Clamp(real - toward * gain, 0, depth);
                var signed = side is ScreenEdge.Right or ScreenEdge.Bottom ? -toward : toward;
                var returned = horizontal
                    ? model.Move(signed, 0, 5000 + i * 10)
                    : model.Move(0, signed, 5000 + i * 10);
                if (!returned) continue;
                Assert.Equal(0, real);
                break;
            }
        }
    }

    [Fact]
    public void Scaler_keeps_the_fraction_between_moves()
    {
        var scaler = new MotionScaler();
        var total = 0;
        for (var i = 0; i < 10; i++) total += scaler.Scale(1, 0, 0.5).Dx;

        Assert.Equal(5, total);
    }
}
