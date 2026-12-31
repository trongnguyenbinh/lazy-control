using System.Diagnostics;

namespace ScreenTrial;

internal static class Clock
{
    public static double Now => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
}
