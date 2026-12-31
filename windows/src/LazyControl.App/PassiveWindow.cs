using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace LazyControl;

public sealed class PassiveWindow : IDisposable
{
    private const int ExtendedStyle = -20;
    private const int Transparent = 0x20;
    private const int ToolWindow = 0x80;
    private const int NoActivate = 0x08000000;
    private const int ActivationHook = 5;
    private const int Activating = 5;
    private const uint KeepSize = 0x0001;
    private const uint KeepInactive = 0x0010;
    private static readonly IntPtr AboveAll = -1;
    private readonly HookProc _refuseActivation;
    private readonly IntPtr _handle;
    private readonly IntPtr _hook;

    public PassiveWindow(Window window, bool takesPointer = false)
    {
        _refuseActivation = RefuseActivation;
        _handle = new WindowInteropHelper(window).Handle;
        SetWindowLong(_handle, ExtendedStyle, GetWindowLong(_handle, ExtendedStyle) | (takesPointer ? 0 : Transparent) | ToolWindow | NoActivate);
        _hook = SetWindowsHookEx(ActivationHook, _refuseActivation, IntPtr.Zero, GetCurrentThreadId());
    }

    public void MoveTo(int x, int y) => SetWindowPos(_handle, AboveAll, x, y, 0, 0, KeepSize | KeepInactive);

    public void Dispose() => UnhookWindowsHookEx(_hook);

    private IntPtr RefuseActivation(int code, IntPtr window, IntPtr data) =>
        code == Activating && window == _handle ? 1 : CallNextHookEx(_hook, code, window, data);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr window, IntPtr data);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    private delegate IntPtr HookProc(int code, IntPtr window, IntPtr data);
}
