using System.Collections.Concurrent;
using LazyControl.Core;

namespace LazyControl.Tests.Phones;

internal sealed class RecordingPlayer : IInputPlayer
{
    private readonly ConcurrentQueue<string> _calls = [];

    public (int X, int Y) Cursor { get; set; } = (500, 500);
    public bool IsBlocked { get; set; }
    public int RepeatDelayMs { get; set; } = 60_000;
    public int RepeatIntervalMs => 30;
    public Action BeforeCall { get; set; } = () => { };
    public IReadOnlyList<string> Calls => [.. _calls];
    public string Typed => string.Concat(Calls.Where(call => call.StartsWith("text ", StringComparison.Ordinal)).Select(call => call[5..]));

    public void MoveTo(int x, int y)
    {
        Cursor = (x, y);
        Add($"move {x} {y}");
    }

    public void Button(MouseButtons button, bool down) => Add($"{button} {Way(down)}");
    public void Wheel(int notches, bool horizontal) => Add($"{(horizontal ? "pan" : "wheel")} {notches}");
    public void Key(int keyId, bool down) => Add($"key {keyId:x} {Way(down)}");
    public void VirtualKey(int virtualKey, bool down) => Add($"vk {virtualKey:x} {Way(down)}");
    public void Media(int virtualKey, bool down) => Add($"media {virtualKey:x} {Way(down)}");
    public void Text(string text) => Add($"text {text}");

    public IReadOnlyList<string> Held()
    {
        var held = new List<string>();
        foreach (var call in Calls)
        {
            if (call.EndsWith(" down", StringComparison.Ordinal)) held.Add(call[..^5]);
            else if (call.EndsWith(" up", StringComparison.Ordinal)) held.Remove(call[..^3]);
        }
        return held;
    }

    public void Forget() => _calls.Clear();

    private static string Way(bool down) => down ? "down" : "up";

    private void Add(string call)
    {
        BeforeCall();
        _calls.Enqueue(call);
    }
}
