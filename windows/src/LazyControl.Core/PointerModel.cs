namespace LazyControl.Core;

public readonly record struct PointerStep(int Dx, int Dy, int SettleMs);

public sealed class PointerModel(ScreenEdge side, int width, int height, double awayFactor, double returnMargin)
{
    private const int PinCounts = 32767;
    private const int SettleMs = 150;
    private const int GraceMs = 500;
    private const int PushResetMs = 400;
    private const double EntryInset = 0.02;

    private readonly double _depth = side is ScreenEdge.Left or ScreenEdge.Right ? width : height;
    private readonly double _cross = side is ScreenEdge.Left or ScreenEdge.Right ? height : width;
    private readonly double _awayFactor = Math.Max(1, awayFactor);
    private double _distance;
    private double _along;
    private double _overshoot;
    private long _lastPush;
    private long _armedAt;

    public double Fraction => _along / _cross;

    public IReadOnlyList<PointerStep> Enter(double fraction, long nowMs)
    {
        var inset = Math.Max(1, (int)Math.Round(_depth * EntryInset));
        var along = (int)Math.Round(Math.Clamp(fraction, 0, 1) * _cross);
        _distance = Math.Min(_depth, inset * _awayFactor);
        _along = along;
        _overshoot = 0;
        _armedAt = nowMs + 2 * SettleMs + GraceMs;
        return side switch
        {
            ScreenEdge.Right => [new(-PinCounts, -PinCounts, SettleMs), new(inset, along, SettleMs)],
            ScreenEdge.Left => [new(PinCounts, -PinCounts, SettleMs), new(-inset, along, SettleMs)],
            ScreenEdge.Bottom => [new(-PinCounts, -PinCounts, SettleMs), new(along, inset, SettleMs)],
            _ => [new(-PinCounts, PinCounts, SettleMs), new(along, -inset, SettleMs)]
        };
    }

    public bool Move(int dx, int dy, long nowMs)
    {
        var (toward, cross) = side switch
        {
            ScreenEdge.Right => (-dx, dy),
            ScreenEdge.Left => (dx, dy),
            ScreenEdge.Bottom => (-dy, dx),
            _ => (dy, dx)
        };
        _along = Math.Clamp(_along + cross, 0, _cross);

        if (toward <= 0)
        {
            _distance = Math.Min(_depth, _distance - toward * _awayFactor);
            if (toward < 0) _overshoot = 0;
            return false;
        }

        var beyond = toward - _distance;
        _distance = Math.Max(0, _distance - toward);
        if (beyond <= 0 || nowMs < _armedAt)
        {
            _overshoot = 0;
            return false;
        }

        _overshoot = nowMs - _lastPush <= PushResetMs ? _overshoot + beyond : beyond;
        _lastPush = nowMs;
        return _overshoot > Math.Max(1, _depth * returnMargin);
    }
}

public sealed class MotionScaler
{
    private double _restX;
    private double _restY;

    public void Reset() => _restX = _restY = 0;

    public (int Dx, int Dy) Scale(int dx, int dy, double speed)
    {
        _restX += dx * speed;
        _restY += dy * speed;
        var x = (int)Math.Truncate(_restX);
        var y = (int)Math.Truncate(_restY);
        _restX -= x;
        _restY -= y;
        return (x, y);
    }
}
