namespace LazyControl.Core;

public sealed class TerminalLock(bool isLocked)
{
    public int Count { get; private set; }

    public bool IsLocked { get; private set; } = isLocked;

    public bool Set(bool isLocked)
    {
        if (isLocked == IsLocked) return false;
        IsLocked = isLocked;
        if (isLocked) Count++;
        return true;
    }

    public bool Counts(TerminalSize size) => size.Locks <= Count
        ? size.Locks == Count && !IsLocked
        : throw new InvalidDataException("The size names a lock that did not happen.");
}
