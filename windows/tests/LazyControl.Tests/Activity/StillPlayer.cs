using LazyControl.Core;

namespace LazyControl.Tests.Activity;

internal sealed class StillPlayer : IInputPlayer
{
    public (int X, int Y) Cursor => (0, 0);
    public bool IsBlocked => false;
    public int RepeatDelayMs => 500;
    public int RepeatIntervalMs => 30;
    public void MoveTo(int x, int y) { }
    public void Button(MouseButtons button, bool down) { }
    public void Wheel(int notches, bool horizontal) { }
    public void Key(int keyId, bool down) { }
    public void Media(int virtualKey, bool down) { }
    public void VirtualKey(int virtualKey, bool down) { }
    public void Text(string text) { }
}
