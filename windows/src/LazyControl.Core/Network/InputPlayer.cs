using System.Runtime.InteropServices;

namespace LazyControl.Core;

public sealed class InputPlayer : IInputPlayer
{
    private const uint MouseInputKind = 0, KeyInputKind = 1;
    private const uint Move = 0x0001, LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010, MiddleDown = 0x0020,
        MiddleUp = 0x0040, SideDown = 0x0080, SideUp = 0x0100, VerticalWheel = 0x0800, HorizontalWheel = 0x1000, VirtualDesk = 0x4000,
        Absolute = 0x8000;
    private const uint Extended = 0x0001, KeyUp = 0x0002, Unicode = 0x0004, ScanCode = 0x0008;
    private const uint BackButton = 1, ForwardButton = 2;
    private const int WheelNotch = 120;
    private const int AbsoluteRange = 65536;
    private const int ScreenLeft = 76, ScreenTop = 77, ScreenWidth = 78, ScreenHeight = 79, ButtonsSwapped = 23;
    private const uint GetKeyboardSpeed = 0x000A, GetKeyboardDelay = 0x0016;
    private const int DelayStepMs = 250, SlowestIntervalMs = 400, FastestIntervalMs = 33, FastestSpeed = 31;
    private const int ScanPause = 0x45, VkPause = 0x13, VkNumLock = 0x90;
    private const uint VirtualKeyToScan = 0;
    private const uint ReadObjects = 0x0001, QueryLimited = 0x1000, QueryToken = 0x0008;
    private const int TokenElevation = 20;

    public (int X, int Y) Cursor => GetCursorPos(out var position) ? (position.X, position.Y) : (0, 0);

    public int RepeatDelayMs => (Setting(GetKeyboardDelay) + 1) * DelayStepMs;

    public int RepeatIntervalMs =>
        SlowestIntervalMs - Setting(GetKeyboardSpeed) * (SlowestIntervalMs - FastestIntervalMs) / FastestSpeed;

    public bool IsBlocked
    {
        get
        {
            var desktop = OpenInputDesktop(0, false, ReadObjects);
            if (desktop == 0) return true;
            CloseDesktop(desktop);
            return !Environment.IsPrivilegedProcess && IsForegroundElevated();
        }
    }

    public void MoveTo(int x, int y)
    {
        var (left, top) = (GetSystemMetrics(ScreenLeft), GetSystemMetrics(ScreenTop));
        var (width, height) = (GetSystemMetrics(ScreenWidth), GetSystemMetrics(ScreenHeight));
        if (width <= 0 || height <= 0) return;
        Send(Mouse(Move | Absolute | VirtualDesk, 0, ToAbsolute(x - left, width), ToAbsolute(y - top, height)));
    }

    public void Button(MouseButtons button, bool down)
    {
        var isSwapped = GetSystemMetrics(ButtonsSwapped) != 0;
        var (flags, data) = button switch
        {
            MouseButtons.Left when isSwapped => (down ? RightDown : RightUp, 0u),
            MouseButtons.Right when isSwapped => (down ? LeftDown : LeftUp, 0u),
            MouseButtons.Left => (down ? LeftDown : LeftUp, 0u),
            MouseButtons.Right => (down ? RightDown : RightUp, 0u),
            MouseButtons.Middle => (down ? MiddleDown : MiddleUp, 0u),
            MouseButtons.Back => (down ? SideDown : SideUp, BackButton),
            _ => (down ? SideDown : SideUp, ForwardButton)
        };
        Send(Mouse(flags, data));
    }

    public void Wheel(int notches, bool horizontal) =>
        Send(Mouse(horizontal ? HorizontalWheel : VerticalWheel, unchecked((uint)(notches * WheelNotch))));

    public void Key(int keyId, bool down)
    {
        var scan = (ushort)keyId;
        var isExtended = KeyMap.IsExtended(keyId);
        if (scan == ScanPause)
        {
            Send(Keyboard((ushort)(isExtended ? VkNumLock : VkPause), scan, (isExtended ? Extended : 0) | (down ? 0 : KeyUp)));
            return;
        }
        Send(Keyboard(0, scan, ScanCode | (isExtended ? Extended : 0) | (down ? 0 : KeyUp)));
    }

    public void VirtualKey(int virtualKey, bool down) =>
        Send(Keyboard((ushort)virtualKey, (ushort)MapVirtualKey((uint)virtualKey, VirtualKeyToScan), down ? 0 : KeyUp));

    public void Text(string text) =>
        Send([.. text.SelectMany(unit => new[] { Keyboard(0, unit, Unicode), Keyboard(0, unit, Unicode | KeyUp) })]);

    public void Media(int virtualKey, bool down) => Send(Keyboard((ushort)virtualKey, 0, Extended | (down ? 0 : KeyUp)));

    public static int ToAbsolute(int offset, int size) => (int)(((long)offset * AbsoluteRange + size - 1) / size);

    private static bool IsForegroundElevated()
    {
        var window = GetForegroundWindow();
        if (window == 0) return false;
        _ = GetWindowThreadProcessId(window, out var processId);
        var process = OpenProcess(QueryLimited, false, processId);
        if (process == 0) return false;
        try
        {
            if (!OpenProcessToken(process, QueryToken, out var token)) return true;
            try
            {
                return GetTokenInformation(token, TokenElevation, out var elevated, sizeof(int), out _) && elevated != 0;
            }
            finally
            {
                CloseHandle(token);
            }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static int Setting(uint action)
    {
        var value = 0;
        return SystemParametersInfo(action, 0, ref value, 0) ? value : 0;
    }

    private static Input Mouse(uint flags, uint data, int x = 0, int y = 0) =>
        new() { Kind = MouseInputKind, Union = new() { Mouse = new() { X = x, Y = y, Data = data, Flags = flags } } };

    private static Input Keyboard(ushort virtualKey, ushort scan, uint flags) =>
        new() { Kind = KeyInputKind, Union = new() { Key = new() { VirtualKey = virtualKey, Scan = scan, Flags = flags } } };

    private static void Send(params Input[] inputs) => SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());

    [StructLayout(LayoutKind.Sequential)]
    private struct Position
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Kind;
        public InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseData Mouse;
        [FieldOffset(0)] public KeyData Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseData
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyData
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public UIntPtr Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint code, uint kind);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Position position);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint update);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll")]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll")]
    private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int size, out int returned);
}
