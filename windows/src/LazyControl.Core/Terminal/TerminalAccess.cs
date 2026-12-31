namespace LazyControl.Core;

public readonly record struct TerminalLoad(int Open, int InTenSeconds, int InAnHour)
{
    private const int MaxOpen = 4;
    private const int MaxInTenSeconds = 4;
    private const int MaxInAnHour = 60;

    public bool IsFull => Open >= MaxOpen || InTenSeconds >= MaxInTenSeconds || InAnHour >= MaxInAnHour;
}

public sealed record TerminalAccess
{
    public bool IsOn { get; init; }
    public bool HasBar { get; init; }
    public bool IsLocked { get; init; } = true;
    public PcPolicy Policy { get; init; } = PcPolicy.Decide(new PcReadings());
    public IReadOnlyList<ShellKind> Shells { get; init; } = [];

    private bool IsPrevented => Policy.Block is not null || !HasBar || Shells.Count == 0;

    public TerminalState StateFor(TerminalPermission permission)
    {
        if (!IsOn || !permission.Allows) return TerminalState.Off;
        if (IsPrevented) return TerminalState.Prevented;
        return IsLocked ? TerminalState.Locked : TerminalState.Ready;
    }

    public TerminalRefusal? RefusalFor(TerminalPermission permission, ShellKind? shell, TerminalLoad load) => StateFor(permission) switch
    {
        TerminalState.Ready when shell is not { } kind || !Shells.Contains(kind) => TerminalRefusal.Unavailable,
        TerminalState.Ready => load.IsFull ? TerminalRefusal.Busy : null,
        TerminalState.Locked => TerminalRefusal.Locked,
        _ => TerminalRefusal.NotAllowed
    };
}
