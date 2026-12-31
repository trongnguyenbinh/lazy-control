using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace ScreenTrial;

internal static partial class Native
{
    public const nint BottomWindow = 1;
    public const nint TopmostWindow = -1;
    public const nint MessageOnlyParent = -3;

    public const int LimitsMessage = 0x24;

    private const int LargestSizeOffset = 32;
    private const int AnySize = 10000;
    private const uint NoActivate = 0x10;
    private const uint ShowWindow = 0x40;
    private const uint HardwareDriver = 1;
    private const uint SupportBgra = 0x20;
    private const uint SdkVersion = 7;

    private static readonly Guid CaptureItemId = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid DxgiDeviceId = new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICaptureItemInterop
    {
        nint CreateForWindow(nint window, in Guid id);
    }

    [ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IBufferBytes
    {
        unsafe void GetBuffer(out byte* bytes, out uint capacity);
    }

    public static GraphicsCaptureItem ItemForWindow(nint window, int owner)
    {
        GetWindowThreadProcessId(window, out var found);
        if (found != owner) throw new InvalidOperationException("The window to capture is not the test window.");
        var pointer = GraphicsCaptureItem.As<ICaptureItemInterop>().CreateForWindow(window, CaptureItemId);
        try { return GraphicsCaptureItem.FromAbi(pointer); }
        finally { Marshal.Release(pointer); }
    }

    public static (IDirect3DDevice Device, nint Direct, nint Context) CreateDevice()
    {
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, HardwareDriver, 0, SupportBgra, 0, 0, SdkVersion, out var device, 0, out var context));
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, DxgiDeviceId, out var dxgi));
        Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var inspectable));
        Marshal.Release(dxgi);
        try { return (MarshalInterface<IDirect3DDevice>.FromAbi(inspectable), device, context); }
        finally { Marshal.Release(inspectable); }
    }

    public static void AllowAnySize(nint limits)
    {
        Marshal.WriteInt32(limits, LargestSizeOffset, AnySize);
        Marshal.WriteInt32(limits, LargestSizeOffset + sizeof(int), AnySize);
    }

    public static void Place(nint window, nint after, int left, int top, int width, int height) =>
        SetWindowPos(window, after, left, top, width, height, NoActivate | ShowWindow);

    [LibraryImport("d3d11.dll")]
    private static partial int D3D11CreateDevice(nint adapter, uint driver, nint software, uint flags, nint levels, uint levelCount,
        uint version, out nint device, nint level, out nint context);

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out int process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int left, int top, int width, int height, uint flags);
}
