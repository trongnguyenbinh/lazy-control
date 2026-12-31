namespace LazyControl.Core;

public sealed class TerminalPace
{
    private const int MaxPerSecond = 2_097_152;
    private const int MaxPerSecondInControl = 524_288;
    private const double StepMs = 10;
    private const long StepsPerSecond = 100;
    private readonly Queue<(long Step, int Bytes)> _sent = [];
    private int _lastSecond;
    private int _currentBytes;
    private long _current;

    public int Next(TerminalWindow window, double now, bool inControl)
    {
        Forget(now);
        var rate = (inControl ? MaxPerSecondInControl : MaxPerSecond) - _lastSecond;
        return Math.Clamp(Math.Min(rate, window.Room(inControl)), 0, TerminalMessage.MaxOutput);
    }

    public void Sent(TerminalWindow window, int bytes, double now)
    {
        window.Add(bytes);
        Forget(now);
        _currentBytes += bytes;
        _lastSecond += bytes;
    }

    private void Forget(double now)
    {
        var current = (long)Math.Floor(now / StepMs);
        if (current != _current)
        {
            if (_currentBytes > 0) _sent.Enqueue((_current, _currentBytes));
            (_current, _currentBytes) = (current, 0);
        }
        while (_sent.TryPeek(out var oldest) && current - oldest.Step > StepsPerSecond) _lastSecond -= _sent.Dequeue().Bytes;
    }
}
