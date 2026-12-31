namespace LazyControl.Core;

public sealed class TerminalReport
{
    private const int ReportAfter = 32_768;
    private const double QuietMs = 100;
    private int _processed;
    private double _lastAt;

    public void Add(int bytes, double now)
    {
        _processed += bytes;
        _lastAt = now;
    }

    public int Due(double now)
    {
        if (_processed < ReportAfter && now - _lastAt < QuietMs) return 0;
        var due = _processed;
        _processed = 0;
        return due;
    }
}
