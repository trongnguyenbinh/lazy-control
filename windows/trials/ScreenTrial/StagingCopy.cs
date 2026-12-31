using System.Runtime.InteropServices;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace ScreenTrial;

internal sealed unsafe class StagingCopy : IDisposable
{
    private const int ReleaseSlot = 2;
    private const int CreateTextureSlot = 5;
    private const int ProtectSlot = 5;
    private const int MapSlot = 14;
    private const int UnmapSlot = 15;
    private const int CopyResourceSlot = 47;
    private const int PixelBytes = 4;
    private const uint Bgra = 87;
    private const uint Staging = 3;
    private const uint ProcessorRead = 0x20000;
    private const uint ReadAccess = 1;

    private static readonly Guid TextureId = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
    private static readonly Guid MultithreadId = new("9B7E4E00-342C-4106-A19F-4F2704F689F0");

    private readonly nint _context;
    private readonly nint _texture;

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureShape
    {
        public uint Width, Height, Levels, Layers, Format, Samples, SampleQuality, Usage, Binding, ProcessorAccess, Other;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped
    {
        public byte* Data;
        public uint RowPitch, DepthPitch;
    }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISurfaceAccess
    {
        nint GetInterface(in Guid id);
    }

    public StagingCopy(nint device, nint context, int width, int height)
    {
        _context = context;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(context, MultithreadId, out var multithread));
        ((delegate* unmanaged<nint, int, int>)Method(multithread, ProtectSlot))(multithread, 1);
        Marshal.Release(multithread);
        var shape = new TextureShape
        {
            Width = (uint)width, Height = (uint)height, Levels = 1, Layers = 1, Format = Bgra, Samples = 1, Usage = Staging, ProcessorAccess = ProcessorRead,
        };
        nint texture;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, TextureShape*, void*, nint*, int>)Method(device, CreateTextureSlot))(device, &shape, null, &texture));
        _texture = texture;
    }

    public void Copy(IDirect3DSurface surface, nint target, int width, int height)
    {
        var source = surface.As<ISurfaceAccess>().GetInterface(TextureId);
        try { ((delegate* unmanaged<nint, nint, nint, void>)Method(_context, CopyResourceSlot))(_context, _texture, source); }
        finally { Marshal.Release(source); }
        Mapped mapped;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)Method(_context, MapSlot))(_context, _texture, 0, ReadAccess, 0, &mapped));
        var row = width * PixelBytes;
        for (var y = 0; y < height; y++)
            Buffer.MemoryCopy(mapped.Data + (long)y * mapped.RowPitch, (byte*)target + (long)y * row, row, row);
        ((delegate* unmanaged<nint, nint, uint, void>)Method(_context, UnmapSlot))(_context, _texture, 0);
    }

    private static nint Method(nint instance, int slot) => ((nint**)instance)[0][slot];

    public void Dispose()
    {
        ((delegate* unmanaged<nint, uint>)Method(_texture, ReleaseSlot))(_texture);
        Marshal.Release(_context);
    }
}
