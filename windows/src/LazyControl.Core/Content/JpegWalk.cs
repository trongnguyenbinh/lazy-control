using System.Buffers.Binary;

namespace LazyControl.Core;

public static class JpegWalk
{
    public const int MaxLarge = 2_097_152;
    private const int MaxSmall = 65_536;
    private const int SmallSide = 256;
    private const int LargeSide = 2048;
    private const int MarkerSize = 2;
    private const int LengthSize = 2;
    private const int Precision = 8;
    private const int FrameStart = 6;
    private const int BytesPerComponent = 3;
    private const int JfifLength = 14;
    private const int MinProfileLength = 14;
    private const byte Mark = 0xff;
    private const byte Start = 0xd8;
    private const byte End = 0xd9;
    private const byte Huffman = 0xc4;
    private const byte Quantization = 0xdb;
    private const byte Restart = 0xdd;
    private const byte Scan = 0xda;
    private const byte Baseline = 0xc0;
    private const byte Progressive = 0xc2;
    private const byte Jfif = 0xe0;
    private const byte Profile = 0xe2;
    private const byte FirstReset = 0xd0;
    private const byte LastReset = 0xd7;

    public static bool Passes(ReadOnlySpan<byte> jpeg, PictureSize size)
    {
        var isLarge = size == PictureSize.Large;
        if (jpeg.Length > (isLarge ? MaxLarge : MaxSmall) || jpeg is not [Mark, Start, ..]) throw Invalid();
        var at = MarkerSize;
        WalkHead(jpeg, ref at, isLarge ? LargeSide : SmallSide);
        return DataEnds(jpeg, at);
    }

    private static void WalkHead(ReadOnlySpan<byte> jpeg, ref int at, int longestSide)
    {
        var hasFrame = false;
        while (true)
        {
            if (!TrySegment(jpeg, ref at, out var marker, out var content)) throw Invalid();
            switch (marker)
            {
                case Huffman or Quantization or Restart:
                    break;
                case Jfif when content.Length == JfifLength && content.StartsWith("JFIF\0"u8):
                case Profile when content.StartsWith("ICC_PROFILE\0"u8) && content.Length >= MinProfileLength:
                    break;
                case Baseline or Progressive when !hasFrame && IsFrame(content, longestSide):
                    hasFrame = true;
                    break;
                case Scan when hasFrame:
                    return;
                default:
                    throw Invalid();
            }
        }
    }

    private static bool DataEnds(ReadOnlySpan<byte> jpeg, int at)
    {
        var isData = true;
        while (true)
        {
            if (isData && !TrySkipData(jpeg, ref at)) return false;
            if (jpeg[at..] is [Mark, End]) return true;
            if (!TrySegment(jpeg, ref at, out var marker, out _) || marker is not (Huffman or Quantization or Restart or Scan)) return false;
            isData = marker == Scan;
        }
    }

    private static bool TrySkipData(ReadOnlySpan<byte> jpeg, ref int at)
    {
        while (true)
        {
            var next = jpeg[at..].IndexOf(Mark);
            if (next < 0 || at + next + 1 >= jpeg.Length) return false;
            at += next;
            if (jpeg[at + 1] is not (0 or >= FirstReset and <= LastReset)) return true;
            at += MarkerSize;
        }
    }

    private static bool TrySegment(ReadOnlySpan<byte> jpeg, ref int at, out byte marker, out ReadOnlySpan<byte> content)
    {
        marker = 0;
        content = [];
        if (jpeg.Length - at < MarkerSize + LengthSize || jpeg[at] != Mark) return false;
        var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + MarkerSize)..]);
        if (length < LengthSize || length > jpeg.Length - at - MarkerSize) return false;
        marker = jpeg[at + 1];
        content = jpeg.Slice(at + MarkerSize + LengthSize, length - LengthSize);
        at += MarkerSize + length;
        return true;
    }

    private static bool IsFrame(ReadOnlySpan<byte> content, int longestSide) =>
        content is [Precision, _, _, _, _, 1 or 3, ..] && content.Length == FrameStart + content[FrameStart - 1] * BytesPerComponent
        && IsSide(content[1..], longestSide) && IsSide(content[3..], longestSide);

    private static bool IsSide(ReadOnlySpan<byte> content, int longest) =>
        BinaryPrimitives.ReadUInt16BigEndian(content) is > 0 and var side && side <= longest;

    private static InvalidDataException Invalid() => new("The picture does not keep to the rules.");
}
