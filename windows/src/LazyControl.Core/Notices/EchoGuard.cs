using System.Security.Cryptography;
using System.Text;

namespace LazyControl.Core;

public sealed class EchoGuard(TimeProvider clock)
{
    private const int MaxKept = 1000;
    private static readonly TimeSpan KeptFor = TimeSpan.FromSeconds(60);
    private readonly Queue<(string Hash, long At)> _seen = [];

    public void Remember(string? title, string? text)
    {
        Forget();
        if (title is null && text is null) return;
        if (_seen.Count == MaxKept) _seen.Dequeue();
        _seen.Enqueue((HashOf(title, text), clock.GetTimestamp()));
    }

    public bool Has(string? title, string? text)
    {
        Forget();
        if (title is null && text is null || _seen.Count == 0) return false;
        var hash = HashOf(title, text);
        return _seen.Any(seen => seen.Hash == hash);
    }

    private void Forget()
    {
        while (_seen.TryPeek(out var first) && clock.GetElapsedTime(first.At) > KeptFor) _seen.Dequeue();
    }

    private static string HashOf(string? title, string? text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title}\0{text}")));
}
