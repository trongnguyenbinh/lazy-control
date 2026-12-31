using System.ComponentModel;
using System.Runtime.InteropServices;

namespace LazyControl.Core;

public sealed class WindowsMachine : IPcMachine
{
    private static readonly byte[] Tone = RingTone.Create();
    private const byte OnMains = 1;
    private const byte NoBattery = 128;
    private const int Full = 100;
    private const int PlaybackDevices = 0;
    private const int ConsoleRole = 0;
    private const int AllContexts = 23;
    private const uint Ethernet = 6;
    private const uint Wireless = 71;
    private const uint BluetoothMedium = 10;
    private const byte HardwareInterface = 1;
    private const byte FilterInterface = 2;
    private const int AddressLength = 6;
    private const int RowsAt = 8;
    private const uint PlayAsync = 0x1;
    private const uint PlayNoDefault = 0x2;
    private const uint PlayFromMemory = 0x4;
    private const uint PlayRepeated = 0x8;
    private const uint AdjustPrivileges = 0x20;
    private const uint QueryToken = 0x8;
    private const uint PrivilegeEnabled = 0x2;
    private const uint Reboot = 0x2;
    private const uint PowerOff = 0x8;
    private const uint PlannedByUser = 0x80000000;
    private const string ShutdownPrivilege = "SeShutdownPrivilege";

    public MachineStatus Read() => MachineStatus.From(ReadBattery, () => WithOutput(null, StatusOf), ReadCanSleep, ReadAdapters);

    public MachineOutput? ReadOutput(string? id = null)
    {
        try
        {
            return WithOutput(id, StatusOf);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void SetVolume(int volume, string? output = null) => WithOutput(output, (_, control) =>
    {
        control.SetMasterVolumeLevelScalar(volume / (float)Full, IntPtr.Zero);
        return true;
    });

    public void SetMuted(bool muted, string? output = null) => WithOutput(output, (_, control) =>
    {
        control.SetMute(muted, IntPtr.Zero);
        return true;
    });

    public void StartTone()
    {
        if (!PlaySound(Marshal.UnsafeAddrOfPinnedArrayElement(Tone, 0), IntPtr.Zero, PlayAsync | PlayNoDefault | PlayFromMemory | PlayRepeated))
            throw new InvalidOperationException("Windows did not play the tone.");
    }

    public void StopTone() => PlaySound(IntPtr.Zero, IntPtr.Zero, 0);

    public void Lock()
    {
        if (!LockWorkStation()) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    public void Sleep()
    {
        TakeShutdownPrivilege();
        if (!SetSuspendState(hibernate: false, force: false, disablesWaking: false)) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    public void EndWindows(CountdownKind kind)
    {
        TakeShutdownPrivilege();
        if (!ExitWindowsEx(kind == CountdownKind.Restart ? Reboot : PowerOff, PlannedByUser)) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private static void TakeShutdownPrivilege()
    {
        if (!OpenProcessToken(GetCurrentProcess(), AdjustPrivileges | QueryToken, out var token)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            if (!LookupPrivilegeValue(null, ShutdownPrivilege, out var id)) throw new Win32Exception(Marshal.GetLastPInvokeError());
            var wanted = new Privilege { Count = 1, Id = id, Attributes = PrivilegeEnabled };
            var isAdjusted = AdjustTokenPrivileges(token, false, ref wanted, 0, IntPtr.Zero, IntPtr.Zero);
            var error = Marshal.GetLastPInvokeError();
            if (!isAdjusted || error != 0) throw new Win32Exception(error);
        }
        finally
        {
            CloseHandle(token);
        }
    }

    private static MachineBattery? ReadBattery() =>
        GetSystemPowerStatus(out var power) && (power.BatteryFlag & NoBattery) == 0 && power.BatteryPercent <= Full
            ? new(power.BatteryPercent, power.LineStatus == OnMains)
            : null;

    private static bool ReadCanSleep() => GetPwrCapabilities(out var power)
        && (power.SleepsAt1 | power.SleepsAt2 | power.SleepsAt3 | power.HasModernStandby) != 0;

    private static MachineOutput StatusOf(string id, IAudioEndpointVolume control)
    {
        control.GetMasterVolumeLevelScalar(out var level);
        control.GetMute(out var muted);
        return new(id, (int)Math.Round(Math.Clamp(level, 0, 1) * Full), muted);
    }

    private static T WithOutput<T>(string? id, Func<string, IAudioEndpointVolume, T> use)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        object? output = null;
        try
        {
            if (id is not null) enumerator.GetDevice(id, out device);
            else if (enumerator.GetDefaultAudioEndpoint(PlaybackDevices, ConsoleRole, out device) != 0 || device is null)
                throw new InvalidOperationException("There is no output.");
            device.GetId(out var name);
            var kind = typeof(IAudioEndpointVolume).GUID;
            device.Activate(ref kind, AllContexts, IntPtr.Zero, out output);
            return use(name, (IAudioEndpointVolume)output);
        }
        finally
        {
            if (output is not null) Marshal.ReleaseComObject(output);
            if (device is not null) Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private static List<string> ReadAdapters()
    {
        if (GetIfTable2(out var table) is var error && error != 0) throw new Win32Exception(error);
        try
        {
            var size = Marshal.SizeOf<Adapter>();
            return Enumerable.Range(0, Marshal.ReadInt32(table))
                .Select(row => Marshal.PtrToStructure<Adapter>(table + RowsAt + row * size))
                .Where(adapter => adapter.Type is Ethernet or Wireless && adapter.PhysicalMedium != BluetoothMedium
                    && (adapter.Flags & (HardwareInterface | FilterInterface)) == HardwareInterface && adapter.AddressLength == AddressLength)
                .Select(adapter => Convert.ToHexStringLower(adapter.Address, 0, AddressLength))
                .Where(WakeAddress.IsValid).Distinct().Order(StringComparer.Ordinal).Take(WakeAddress.MaxCount).ToList();
        }
        finally
        {
            FreeMibTable(table);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte LineStatus, BatteryFlag, BatteryPercent, SystemStatus;
        public uint BatteryLife, FullBatteryLife;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Adapter
    {
        public ulong Luid;
        public uint Index;
        public Guid Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
        public string Alias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
        public string Description;
        public uint AddressLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] Address;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] PermanentAddress;
        public uint Mtu, Type, TunnelType, MediaType, PhysicalMedium, AccessType, DirectionType;
        public byte Flags;
        public uint OperStatus, AdminStatus, MediaConnectState;
        public Guid NetworkId;
        public uint ConnectionType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)]
        public ulong[] Counters;
    }

    [StructLayout(LayoutKind.Explicit, Size = 76)]
    private struct PowerCapabilities
    {
        [FieldOffset(3)]
        public byte SleepsAt1;
        [FieldOffset(4)]
        public byte SleepsAt2;
        [FieldOffset(5)]
        public byte SleepsAt3;
        [FieldOffset(20)]
        public byte HasModernStandby;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Privilege
    {
        public uint Count;
        public long Id;
        public uint Attributes;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int states, out IntPtr devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice? device);

        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid kind, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object part);
        void OpenPropertyStore(int access, out IntPtr store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr listener);
        void UnregisterControlChangeNotify(IntPtr listener);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float decibels, IntPtr context);
        void SetMasterVolumeLevelScalar(float level, IntPtr context);
        void GetMasterVolumeLevel(out float decibels);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float decibels, IntPtr context);
        void SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
        void GetChannelVolumeLevel(uint channel, out float decibels);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, IntPtr context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ExitWindowsEx(uint flags, uint reason);

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force,
        [MarshalAs(UnmanagedType.U1)] bool disablesWaking);

    [DllImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool GetPwrCapabilities(out PowerCapabilities capabilities);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out long id);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr token, bool disablesAll, ref Privilege wanted, int size, IntPtr previous, IntPtr previousSize);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    [DllImport("iphlpapi.dll")]
    private static extern int GetIfTable2(out IntPtr table);

    [DllImport("iphlpapi.dll")]
    private static extern void FreeMibTable(IntPtr table);
}
