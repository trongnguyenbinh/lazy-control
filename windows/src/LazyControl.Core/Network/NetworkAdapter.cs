namespace LazyControl.Core;

public sealed record NetworkAdapter(IReadOnlyList<string> Ids, int Problem)
{
    private const int DisabledProblem = 22;
    private static readonly string[] CableIds =
    [
        @"USB\Class_E0&SubClass_01&Prot_03",
        @"USB\Class_EF&SubClass_04&Prot_01",
        @"USB\MS_COMP_RNDIS",
        @"USB\Class_02&SubClass_0D",
        @"USB\MS_COMP_WINNCM"
    ];

    public bool IsDisabledCable => Problem == DisabledProblem
        && Ids.Any(id => CableIds.Any(cable => id.StartsWith(cable, StringComparison.OrdinalIgnoreCase)));
}
