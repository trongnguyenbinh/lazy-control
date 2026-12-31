using LazyControl.Core;

namespace LazyControl.Tests.Crossing;

public sealed class ShakeDetectorTests
{
    private const int StepMs = 10;
    private readonly ShakeDetector _detector = new();
    private long _now = 1000;
    private int _x = 900;
    private int _y = 500;

    [Fact]
    public void AFastShakeIsSeen() => Assert.Equal(1, Shake(strokes: 7, length: 200, strokeMs: 100));

    [Fact]
    public void AShakeUpAndDownIsSeen() => Assert.Equal(1, Shake(strokes: 7, length: 200, strokeMs: 100, isUpright: true));

    [Fact]
    public void AShakeWithATremorInEachStrokeIsSeen()
    {
        var seen = 0;
        for (var stroke = 0; stroke < 7; stroke++)
        {
            var sign = stroke % 2 == 0 ? 1 : -1;
            foreach (var part in new[] { 80, -10, 80, -10, 60 }) seen += Move(sign * part, 0, 20);
        }
        Assert.Equal(1, seen);
    }

    [Theory]
    [InlineData(4, 200, 100)]
    [InlineData(20, 200, 300)]
    [InlineData(20, 40, 50)]
    [InlineData(1, 5000, 100)]
    public void OtherMovesAreNoShake(int strokes, int length, int strokeMs) => Assert.Equal(0, Shake(strokes, length, strokeMs));

    [Fact]
    public void LargeCirclesAreNoShake()
    {
        var seen = 0;
        for (var step = 0; step < 200; step++)
        {
            var angle = 2 * Math.PI * step * StepMs / 500;
            seen += MoveTo(900 + (int)(300 * Math.Cos(angle)), 500 + (int)(300 * Math.Sin(angle)), StepMs);
        }
        Assert.Equal(0, seen);
    }

    [Fact]
    public void ADraggedShakeIsNotSeen() => Assert.Equal(0, Shake(strokes: 20, length: 200, strokeMs: 100, isDragging: true));

    [Fact]
    public void TheMovesBeforeAButtonWasHeldDoNotCount()
    {
        Assert.Equal(0, Shake(strokes: 5, length: 200, strokeMs: 100));
        Assert.Equal(0, Shake(strokes: 1, length: 200, strokeMs: 100, isDragging: true));
        Assert.Equal(0, Shake(strokes: 5, length: 200, strokeMs: 100));
        Assert.Equal(1, Shake(strokes: 3, length: 200, strokeMs: 100));
    }

    [Fact]
    public void ALongShakeIsReportedAtMostOnceASecond()
    {
        var seen = Shake(strokes: 40, length: 200, strokeMs: 100);
        Assert.InRange(seen, 2, 4);
    }

    [Fact]
    public void APauseStartsAgain()
    {
        Assert.Equal(0, Shake(strokes: 5, length: 200, strokeMs: 100));
        _now += 2000;
        Assert.Equal(0, Shake(strokes: 4, length: 200, strokeMs: 100));
    }

    private int Shake(int strokes, int length, int strokeMs, bool isUpright = false, bool isDragging = false)
    {
        var seen = 0;
        var steps = strokeMs / StepMs;
        for (var stroke = 0; stroke < strokes; stroke++)
        {
            var part = (stroke % 2 == 0 ? length : -length) / steps;
            for (var step = 0; step < steps; step++) seen += Move(isUpright ? 0 : part, isUpright ? part : 0, StepMs, isDragging);
        }
        return seen;
    }

    private int Move(int dx, int dy, int ms, bool isDragging = false) => MoveTo(_x + dx, _y + dy, ms, isDragging);

    private int MoveTo(int x, int y, int ms, bool isDragging = false)
    {
        (_x, _y) = (x, y);
        _now += ms;
        return _detector.Feed(x, y, isDragging, _now) ? 1 : 0;
    }
}
