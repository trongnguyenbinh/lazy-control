using System.ComponentModel;
using System.Runtime.InteropServices;

namespace LazyControl.Core;

public sealed class InputHook : IDisposable
{
    private const int KeyboardHook = 13, MouseHook = 14;
    private const uint Quit = 0x0012, Timer = 0x0113, Reload = 0x8000;
    private const uint RefreshIntervalMs = 5000;
    private readonly HookInput _input;
    private readonly HookProc _keyboardProc;
    private readonly HookProc _mouseProc;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private IntPtr _keyboard;
    private IntPtr _mouse;
    private Win32Exception? _error;

    public InputHook(HookInput input)
    {
        _input = input;
        _keyboardProc = OnKeyboard;
        _mouseProc = OnMouse;
        _thread = new Thread(Run) { IsBackground = true, Name = "Input hook", Priority = ThreadPriority.Highest };
        _thread.Start();
        _ready.Wait();
        if (_error is not null) throw _error;
    }

    public static void MoveCursor(int x, int y) => SetCursorPos(x, y);

    public void Reinstall() => PostThreadMessage(_threadId, Reload, 0, 0);

    public void Dispose()
    {
        PostThreadMessage(_threadId, Quit, 0, 0);
        _thread.Join(2000);
    }

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        PeekMessage(out _, 0, 0, 0, 0);
        _error = Install();
        _ready.Set();
        if (_error is not null) return;
        SetTimer(0, 0, RefreshIntervalMs, 0);
        while (GetMessage(out var message, 0, 0, 0) > 0)
        {
            if (message.Id is Timer or Reload) Refresh();
        }
        Remove(_keyboard, _mouse);
    }

    private void Refresh()
    {
        var (keyboard, mouse) = (_keyboard, _mouse);
        if (Install() is { } error)
        {
            _input.RefreshFailed(error.Message);
            return;
        }
        _input.Refreshed();
        if (!Remove(keyboard, mouse)) _input.Lost();
    }

    private Win32Exception? Install()
    {
        var module = GetModuleHandle(null);
        var keyboard = SetWindowsHookEx(KeyboardHook, _keyboardProc, module, 0);
        var mouse = keyboard == 0 ? 0 : SetWindowsHookEx(MouseHook, _mouseProc, module, 0);
        if (mouse == 0)
        {
            var error = new Win32Exception(Marshal.GetLastWin32Error());
            if (keyboard != 0) Remove(keyboard);
            return error;
        }
        _keyboard = keyboard;
        _mouse = mouse;
        return null;
    }

    private static bool Remove(params IntPtr[] hooks)
    {
        PeekMessage(out _, 0, 0, 0, 0);
        return hooks.Count(UnhookWindowsHookEx) == hooks.Length;
    }

    private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            var key = Marshal.PtrToStructure<KeyData>(data);
            if (_input.Key(KeyStroke.Decode(key.VirtualKey, key.Scan, key.Flags))) return 1;
        }
        return CallNextHookEx(0, code, message, data);
    }

    private IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            var mouse = Marshal.PtrToStructure<MouseData>(data);
            if (!GetCursorPos(out var cursor)) cursor = new() { X = mouse.X, Y = mouse.Y };
            if (_input.Mouse(MouseInput.Decode((int)message, mouse.X, mouse.Y, mouse.Data, mouse.Flags, cursor.X, cursor.Y)))
                return 1;
        }
        return CallNextHookEx(0, code, message, data);
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyData
    {
        public uint VirtualKey, Scan, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseData
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Position
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Id;
        public UIntPtr Wide;
        public IntPtr Long;
        public uint Time;
        public Position Position;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int kind, HookProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Message message, IntPtr window, uint first, uint last);

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out Message message, IntPtr window, uint first, uint last, uint remove);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wide, IntPtr data);

    [DllImport("user32.dll")]
    private static extern UIntPtr SetTimer(IntPtr window, UIntPtr id, uint milliseconds, IntPtr callback);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Position position);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
