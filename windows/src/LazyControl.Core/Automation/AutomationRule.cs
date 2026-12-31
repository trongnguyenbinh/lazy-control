namespace LazyControl.Core;

public enum AutomationEvent { Connects, Leaves, TakesControl, FilesArrive }

public enum AutomationAction { Lock, Mute, Unmute, Show }

public sealed record AutomationRule(int Number, AutomationEvent When, string? Device, AutomationAction Do, bool IsOn = true)
{
    public DateTimeOffset? Ran { get; init; }

    public bool IsSame(AutomationRule other) => (When, Device, Do) == (other.When, other.Device, other.Do);
}
