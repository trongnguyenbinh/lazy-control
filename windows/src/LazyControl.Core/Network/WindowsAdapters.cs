using System.Runtime.InteropServices;
using System.Text;

namespace LazyControl.Core;

public static class WindowsAdapters
{
    private const string NetworkClass = "{4d36e972-e325-11ce-bfc1-08002be10318}";
    private const uint PresentOfClass = 0x00000300;
    private const uint HardwareIds = 2;
    private const uint CompatibleIds = 3;
    private const uint HasProblem = 0x00000400;
    private const int Success = 0;
    private const int BufferTooSmall = 0x1A;
    private const int MaxTries = 3;

    public static IReadOnlyList<NetworkAdapter>? Read() => InstanceIds()?.Select(From).OfType<NetworkAdapter>().ToList();

    private static IReadOnlyList<string>? InstanceIds()
    {
        for (var tries = 0; tries < MaxTries; tries++)
        {
            if (CM_Get_Device_ID_List_SizeW(out var length, NetworkClass, PresentOfClass) != Success) return null;
            var buffer = new char[length];
            var result = CM_Get_Device_ID_ListW(NetworkClass, buffer, length, PresentOfClass);
            if (result == Success) return Split(new(buffer));
            if (result != BufferTooSmall) return null;
        }
        return null;
    }

    private static NetworkAdapter? From(string instanceId)
    {
        if (CM_Locate_DevNodeW(out var device, instanceId, 0) != Success) return null;
        if (CM_Get_DevNode_Status(out var status, out var problem, device, 0) != Success) return null;
        return new([.. Property(device, HardwareIds), .. Property(device, CompatibleIds)], (status & HasProblem) == 0 ? 0 : (int)problem);
    }

    private static IReadOnlyList<string> Property(uint device, uint property)
    {
        uint size = 0;
        if (CM_Get_DevNode_Registry_PropertyW(device, property, IntPtr.Zero, null, ref size, 0) != BufferTooSmall) return [];
        var buffer = new byte[size];
        return CM_Get_DevNode_Registry_PropertyW(device, property, IntPtr.Zero, buffer, ref size, 0) == Success
            ? Split(Encoding.Unicode.GetString(buffer, 0, (int)size)) : [];
    }

    private static IReadOnlyList<string> Split(string list) => list.Split('\0', StringSplitOptions.RemoveEmptyEntries);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint device, string instanceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint device, uint flags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_Registry_PropertyW(uint device, uint property, IntPtr type, [Out] byte[]? buffer, ref uint size, uint flags);
}
