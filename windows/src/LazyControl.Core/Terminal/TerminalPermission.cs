namespace LazyControl.Core;

public sealed record TerminalPermission(bool IsPc, bool IsGiven = false, bool IsStopped = false)
{
    public bool Allows => IsPc && IsGiven && !IsStopped;

    public TerminalPermission Given() => IsPc ? new(true, IsGiven: true) : this;

    public TerminalPermission Removed() => new(IsPc);

    public TerminalPermission Stopped() => this with { IsStopped = IsGiven };

    public TerminalPermission AllowedAgain() => this with { IsStopped = false };

    public TerminalPermission PairedAgain() => Removed();

    public TerminalPermission OfKind(bool isPc) => isPc == IsPc ? this : new(isPc);
}
