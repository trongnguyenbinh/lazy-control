namespace LazyControl.Core;

public interface IInputPlayer
{
    (int X, int Y) Cursor { get; }
    bool IsBlocked { get; }
    int RepeatDelayMs { get; }
    int RepeatIntervalMs { get; }
    void MoveTo(int x, int y);
    void Button(MouseButtons button, bool down);
    void Wheel(int notches, bool horizontal);
    void Key(int keyId, bool down);
    void VirtualKey(int virtualKey, bool down);
    void Text(string text);
    void Media(int virtualKey, bool down);
}

public sealed class ReportPlayer(IInputPlayer player, Func<long> clock)
{
    private const int UsageStart = 2;
    private const int ButtonCode = 0x100, VirtualKeyCode = 0x200, MediaCode = 0x1000;
    private const byte EnterUsage = 0x28, TabUsage = 0x2B, ShiftUsage = 0xE1;
    private static readonly MouseButtons[] Buttons = Enum.GetValues<MouseButtons>().Where(button => button != MouseButtons.None).ToArray();
    private readonly List<byte> _held = [];
    private readonly Dictionary<int, Action> _missed = [];
    private MouseButtons _buttons;
    private int _media;
    private byte _repeating;
    private long _repeatAt;

    public bool UsesVirtualKeys { get; set; }
    public bool HasMissed => _missed.Count > 0;
    public bool HasButtons => _buttons != MouseButtons.None;

    public (int Dx, int Dy) Play(byte id, byte[] report)
    {
        ReleaseMissed();
        if (id == Hid.KeyboardId) PlayKeys(report);
        else if (id == Hid.ConsumerId) PlayMedia(KeyMap.MediaKey((ushort)(report[0] | report[1] << 8)));
        else
        {
            var (buttons, dx, dy, wheel, pan) = Hid.ReadMouse(report);
            PlayMouse(buttons, wheel, pan);
            return (dx, dy);
        }
        return (0, 0);
    }

    public void PlayMouse(MouseButtons buttons, int wheel, int pan)
    {
        ReleaseMissed();
        PlayButtons(buttons);
        if (wheel != 0) player.Wheel(wheel, false);
        if (pan != 0) player.Wheel(pan, true);
    }

    public void Type(string text)
    {
        ReleaseMissed();
        var start = 0;
        for (var index = 0; index <= text.Length; index++)
        {
            if (index < text.Length && text[index] is not ('\n' or '\t')) continue;
            if (index > start) player.Text(text[start..index]);
            if (index < text.Length) Tap(text[index] == '\n' ? [ShiftUsage, EnterUsage] : [TabUsage]);
            start = index + 1;
        }
    }

    public void Repeat()
    {
        var now = clock();
        if (_repeating == 0 || now < _repeatAt) return;
        Press(_repeating, true);
        _repeatAt = now + player.RepeatIntervalMs;
    }

    public void ReleaseMissed()
    {
        if (_missed.Count == 0 || player.IsBlocked) return;
        foreach (var release in _missed.Values) release();
        _missed.Clear();
    }

    public void Release()
    {
        PlayKeys(new byte[UsageStart]);
        PlayMedia(0);
        PlayButtons(MouseButtons.None);
    }

    private void PlayKeys(byte[] report)
    {
        var next = new List<byte>();
        for (var bit = 0; bit < 8; bit++)
            if ((report[0] & (1 << bit)) != 0) next.Add((byte)(Hid.FirstModifierUsage + bit));
        next.AddRange(report.Skip(UsageStart).Where(usage => usage is not 0 and < Hid.FirstModifierUsage).Distinct());

        foreach (var usage in _held.Except(next).Reverse().ToList())
        {
            _held.Remove(usage);
            if (_repeating == usage) _repeating = 0;
            Release(usage);
        }
        foreach (var usage in next.Except(_held).ToList())
        {
            _held.Add(usage);
            Press(usage, true);
            if (usage >= Hid.FirstModifierUsage) continue;
            _repeating = usage;
            _repeatAt = clock() + player.RepeatDelayMs;
        }
    }

    private void Tap(byte[] usages)
    {
        foreach (var usage in usages) Press(usage, true);
        foreach (var usage in usages.Reverse()) Release(usage);
    }

    private void Press(byte usage, bool down)
    {
        if (UsesVirtualKeys && KeyMap.VirtualKey(usage) is not 0 and var virtualKey) player.VirtualKey(virtualKey, down);
        else if (KeyMap.TryGetKey(usage, out var keyId)) player.Key(keyId, down);
    }

    private void Release(byte usage)
    {
        if (UsesVirtualKeys && KeyMap.VirtualKey(usage) is not 0 and var virtualKey)
            Release(VirtualKeyCode + usage, () => player.VirtualKey(virtualKey, false));
        else if (KeyMap.TryGetKey(usage, out var keyId)) Release(usage, () => player.Key(keyId, false));
    }

    private void PlayMedia(int next)
    {
        if (next == _media) return;
        var last = _media;
        _media = next;
        if (last != 0) Release(MediaCode + last, () => player.Media(last, false));
        if (next != 0) player.Media(next, true);
    }

    private void PlayButtons(MouseButtons next)
    {
        var changed = _buttons ^ next;
        _buttons = next;
        foreach (var button in Buttons.Where(button => changed.HasFlag(button)))
        {
            if (next.HasFlag(button)) player.Button(button, true);
            else Release(ButtonCode + (int)button, () => player.Button(button, false));
        }
    }

    private void Release(int code, Action release)
    {
        if (player.IsBlocked) _missed[code] = release;
        release();
    }
}
