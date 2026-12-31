namespace LazyControl.Core;

public sealed class ShakeDetector
{
    private const int MinStroke = 80;
    private const int TurnsToFire = 5;
    private const int WindowMs = 800;
    private const int RestMs = 1000;
    private readonly Axis _horizontal = new();
    private readonly Axis _vertical = new();
    private long _restsUntil;

    public bool Feed(int x, int y, bool isDragging, long nowMs)
    {
        if (isDragging)
        {
            Reset();
            return false;
        }
        if (nowMs < _restsUntil) return false;
        var isShaken = _horizontal.Feed(x, nowMs) | _vertical.Feed(y, nowMs);
        if (!isShaken) return false;
        Reset();
        _restsUntil = nowMs + RestMs;
        return true;
    }

    private void Reset()
    {
        _horizontal.Reset();
        _vertical.Reset();
    }

    private sealed class Axis
    {
        private readonly long[] _turns = new long[TurnsToFire];
        private int _count;
        private int _direction;
        private int? _low;
        private int _high;

        public bool Feed(int position, long nowMs)
        {
            _high = _low is null ? position : Math.Max(_high, position);
            _low = Math.Min(_low ?? position, position);
            if (_direction <= 0 && position - _low >= MinStroke) return Turn(1, position, nowMs);
            return _direction >= 0 && _high - position >= MinStroke && Turn(-1, position, nowMs);
        }

        public void Reset()
        {
            _count = 0;
            _direction = 0;
            _low = null;
        }

        private bool Turn(int direction, int position, long nowMs)
        {
            var isFirstStroke = _direction == 0;
            _direction = direction;
            _low = _high = position;
            if (isFirstStroke) return false;
            _turns[_count++ % TurnsToFire] = nowMs;
            return _count >= TurnsToFire && nowMs - _turns[_count % TurnsToFire] <= WindowMs;
        }
    }
}
