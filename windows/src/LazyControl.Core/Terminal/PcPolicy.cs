namespace LazyControl.Core;

public enum TerminalBlock { Policy, Organization, Elevated, ElevatesWithoutAsking, AsksOnNormalDesktop }

public readonly record struct PolicyValue(bool IsRead, int? Number)
{
    public static PolicyValue Failed => default;
    public static PolicyValue Missing => new(true, null);

    public static PolicyValue Of(int number) => new(true, number);

    public int? Or(int usual) => IsRead ? Number ?? usual : null;
}

public sealed record PcReadings
{
    public bool? IsElevated { get; init; }
    public bool? IsAdministrator { get; init; }
    public bool? IsInDomain { get; init; }
    public bool? IsInEntra { get; init; }
    public bool? IsManaged { get; init; }
    public PolicyValue ConsentPromptBehaviorAdmin { get; init; }
    public PolicyValue PromptOnSecureDesktop { get; init; }
    public PolicyValue AllowRemoteShellAccess { get; init; }
    public PolicyValue DisableCommandPrompt { get; init; }
    public PolicyValue AllowTerminal { get; init; }

    public bool IsOfCompany => IsInDomain != false || IsInEntra != false || IsManaged != false;
}

public sealed record PcPolicy(TerminalBlock? Block, bool AllowsCommandPrompt, bool AllowsViewing)
{
    private const int Off = 0;
    private const int On = 1;
    private const int NotSet = -1;
    private const int UsualConsentPrompt = 5;

    public static PcPolicy Decide(PcReadings readings) => new(BlockOf(readings), readings.DisableCommandPrompt.Or(Off) == Off,
        AllowsTerminals(readings));

    private static TerminalBlock? BlockOf(PcReadings readings)
    {
        if (!AllowsTerminals(readings) || readings.AllowRemoteShellAccess.Or(On) is null or Off) return TerminalBlock.Policy;
        if (readings.IsOfCompany && readings.AllowTerminal.Or(NotSet) != On) return TerminalBlock.Organization;
        if (readings.IsElevated != false) return TerminalBlock.Elevated;
        if (readings.IsAdministrator != false && readings.ConsentPromptBehaviorAdmin.Or(UsualConsentPrompt) is null or Off)
            return TerminalBlock.ElevatesWithoutAsking;
        return readings.PromptOnSecureDesktop.Or(On) is null or Off ? TerminalBlock.AsksOnNormalDesktop : null;
    }

    private static bool AllowsTerminals(PcReadings readings) => readings.AllowTerminal.Or(NotSet) is not (null or Off);
}
