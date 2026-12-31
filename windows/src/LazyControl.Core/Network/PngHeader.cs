using System.Buffers.Binary;

namespace LazyControl.Core;

internal static class PngHeader
{
    private const int WidthAt = 16, HeightAt = 20, Size = 24;

    public static (uint Width, uint Height)? SizeOf(ReadOnlySpan<byte> png)
    {
        ReadOnlySpan<byte> signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13,
            (byte)'I', (byte)'H', (byte)'D', (byte)'R'];
        if (png.Length < Size || !png.StartsWith(signature)) return null;
        return (BinaryPrimitives.ReadUInt32BigEndian(png[WidthAt..]), BinaryPrimitives.ReadUInt32BigEndian(png[HeightAt..]));
    }
}
