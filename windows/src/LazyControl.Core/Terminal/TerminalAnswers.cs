using System.Text;

namespace LazyControl.Core;

internal sealed class TerminalAnswers(TimeProvider clock)
{
    private const int MaxPerSecond = 10;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private readonly Queue<long> _times = [];
    private readonly StringBuilder _waiting = new();

    public void Add(string answer)
    {
        while (_times.TryPeek(out var oldest) && clock.GetElapsedTime(oldest) >= Second) _times.Dequeue();
        if (_times.Count >= MaxPerSecond) return;
        _times.Enqueue(clock.GetTimestamp());
        _waiting.Append(answer);
    }

    public byte[] Take()
    {
        if (_waiting.Length == 0) return [];
        var answers = Encoding.ASCII.GetBytes($"{_waiting}");
        _waiting.Clear();
        return answers;
    }
}
