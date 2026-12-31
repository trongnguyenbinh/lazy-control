using System.Runtime.InteropServices;

namespace LazyControl;

public static class FullScreen
{
    private const int Away = 1;
    private const int Presenting = 4;

    public static bool IsShown => SHQueryUserNotificationState(out var state) == 0 && state is >= Away and <= Presenting;

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
