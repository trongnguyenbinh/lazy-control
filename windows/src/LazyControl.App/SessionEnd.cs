using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace LazyControl;

public sealed class SessionEnd
{
    private const uint QueryEndSession = 0x0011;
    private const uint EndSession = 0x0016;
    private const uint Destroyed = 0x0082;
    private const nuint Id = 1;
    private const int MaxClassName = 256;
    private const string WpfClass = "HwndWrapper[";
    private readonly Action _ends;
    private readonly Action _stays;
    private readonly SubclassProc _answer;
    private bool _hasEnded;

    public SessionEnd(Action ends, Action stays)
    {
        _ends = ends;
        _stays = stays;
        _answer = Answer;
        var windows = new List<IntPtr>();
        EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
        {
            if (IsInternal(window)) windows.Add(window);
            return true;
        }, 0);
        IsWatching = windows.Count > 0 && windows.TrueForAll(window => SetWindowSubclass(window, _answer, Id, 0));
        if (IsWatching) return;
        foreach (var window in windows) RemoveWindowSubclass(window, _answer, Id);
    }

    public bool IsWatching { get; }

    private static bool IsInternal(IntPtr window)
    {
        var name = new char[MaxClassName];
        var length = GetClassName(window, name, name.Length);
        return new string(name, 0, length).StartsWith(WpfClass, StringComparison.Ordinal) && HwndSource.FromHwnd(window) is null;
    }

    private IntPtr Answer(IntPtr window, uint message, IntPtr wide, IntPtr data, nuint id, nuint reference)
    {
        switch (message)
        {
            case QueryEndSession:
                return 1;
            case EndSession:
                Finish(wide != 0);
                return 0;
            case Destroyed:
                RemoveWindowSubclass(window, _answer, id);
                break;
        }
        return DefSubclassProc(window, message, wide, data);
    }

    private void Finish(bool isEnding)
    {
        if (_hasEnded) return;
        _hasEnded = isEnding;
        if (isEnding) _ends();
        else _stays();
    }

    private delegate bool WindowFound(IntPtr window, IntPtr data);

    private delegate IntPtr SubclassProc(IntPtr window, uint message, IntPtr wide, IntPtr data, nuint id, nuint reference);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint thread, WindowFound found, IntPtr data);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, [Out] char[] name, int length);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr window, SubclassProc answer, nuint id, nuint reference);

    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(IntPtr window, SubclassProc answer, nuint id);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr window, uint message, IntPtr wide, IntPtr data);
}
