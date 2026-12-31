namespace LazyControl.Core;

public sealed class PictureStore(TimeProvider clock)
{
    private const int MaxHeld = 64;
    private const int MaxOpen = 10;
    public static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(10);
    private readonly LinkedList<(string Name, byte[] Png)> _held = [];
    private readonly Dictionary<string, long> _open = [];
    private readonly List<string> _waiting = [];

    public void Want(string name)
    {
        if (Find(name) is not null || _open.ContainsKey(name) || _waiting.Contains(name)) return;
        _waiting.Add(name);
        if (_waiting.Count > MaxHeld) _waiting.RemoveAt(0);
    }

    public IReadOnlyList<string> TakeQuestions()
    {
        foreach (var late in _open.Where(open => clock.GetElapsedTime(open.Value) >= AnswerLimit).Select(open => open.Key).ToList()) _open.Remove(late);
        var now = _waiting.Take(MaxOpen - _open.Count).ToList();
        _waiting.RemoveRange(0, now.Count);
        foreach (var name in now) _open[name] = clock.GetTimestamp();
        return now;
    }

    public bool TakeAnswer(string name) => _open.Remove(name);

    public void Hold(string name, byte[] png)
    {
        _held.AddLast((name, png));
        if (_held.Count > MaxHeld) _held.RemoveFirst();
    }

    public byte[]? Find(string name)
    {
        for (var node = _held.First; node is not null; node = node.Next)
        {
            if (node.Value.Name != name) continue;
            _held.Remove(node);
            _held.AddLast(node);
            return node.Value.Png;
        }
        return null;
    }

    public void EndSession()
    {
        _open.Clear();
        _waiting.Clear();
    }
}
