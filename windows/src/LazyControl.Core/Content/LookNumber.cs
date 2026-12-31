namespace LazyControl.Core;

public enum LookEffect { Takes, Waits, Refuses }

public sealed class LookNumber(int highest = 0)
{
    private int _highest = highest;

    public int Value { get; private set; }

    public static LookEffect EffectOf(int on, bool isOpen, int look)
    {
        if (on == 0 || look != on) return LookEffect.Refuses;
        return isOpen ? LookEffect.Takes : LookEffect.Waits;
    }

    public bool TryBegin()
    {
        if (_highest == int.MaxValue) return false;
        Value = ++_highest;
        return true;
    }

    public void End() => Value = 0;
}
