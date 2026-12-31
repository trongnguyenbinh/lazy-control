using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

namespace ScreenTrial;

internal sealed class WindowCapture : IDisposable
{
    private const int PoolSize = 3;
    private const int PixelBytes = 4;

    private readonly IDirect3DDevice _device;
    private readonly Direct3D11CaptureFramePool _pool;
    private readonly GraphicsCaptureSession _session;
    private readonly nint _direct;
    private readonly StagingCopy _staging;

    public WindowCapture(nint window, int owner)
    {
        (_device, _direct, var context) = Native.CreateDevice();
        var item = Native.ItemForWindow(window, owner);
        Size = item.Size;
        _staging = new StagingCopy(_direct, context, Size.Width, Size.Height);
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, PoolSize, Size);
        _session = _pool.CreateCaptureSession(item);
        _session.IsCursorCaptureEnabled = false;
    }

    public SizeInt32 Size { get; }

    public string Border
    {
        get
        {
            try { return _session.IsBorderRequired ? "required" : "not required"; }
            catch (Exception error) when (error is InvalidCastException or COMException or NotImplementedException) { return "not offered by this Windows"; }
        }
    }

    public event Action<Direct3D11CaptureFrame>? Arrived;

    public void Start()
    {
        _pool.FrameArrived += (pool, _) =>
        {
            while (pool.TryGetNextFrame() is { } frame)
                using (frame) Arrived?.Invoke(frame);
        };
        _session.StartCapture();
    }

    public void CopyDirectly(Direct3D11CaptureFrame frame, nint target)
    {
        using var surface = frame.Surface;
        _staging.Copy(surface, target, Size.Width, Size.Height);
    }

    public static unsafe void CopyThroughBitmap(Direct3D11CaptureFrame frame, nint target, int width, int height)
    {
        using var surface = frame.Surface;
        using var bitmap = SoftwareBitmap.CreateCopyFromSurfaceAsync(surface, BitmapAlphaMode.Ignore).AsTask().GetAwaiter().GetResult();
        using var buffer = bitmap.LockBuffer(BitmapBufferAccessMode.Read);
        using var reference = buffer.CreateReference();
        reference.As<Native.IBufferBytes>().GetBuffer(out var bytes, out _);
        var plane = buffer.GetPlaneDescription(0);
        var row = width * PixelBytes;
        for (var y = 0; y < height; y++)
            Buffer.MemoryCopy(bytes + plane.StartIndex + (long)y * plane.Stride, (byte*)target + (long)y * row, row, row);
    }

    public void Dispose()
    {
        _session.Dispose();
        _pool.Dispose();
        _staging.Dispose();
        Marshal.Release(_direct);
        _device.Dispose();
    }
}
