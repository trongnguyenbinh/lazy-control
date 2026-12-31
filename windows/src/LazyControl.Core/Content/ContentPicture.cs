using System.Buffers.Binary;

namespace LazyControl.Core;

public enum PictureSize : byte { Small = 1, Large = 2 }

public sealed record PictureAsk(int Request, uint Entry, PictureSize Size)
{
    public const int Length = 9;
    private const int EntryAt = 4;
    private const int SizeAt = 8;

    public static PictureAsk Read(byte[] content) =>
        BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(EntryAt)) is > 0 and var entry
            ? new(ContentMessage.RequestOf(content), entry, (PictureSize)content[SizeAt])
            : throw JsonFields.Invalid();

    public byte[] ToBytes()
    {
        var content = new byte[Length];
        BinaryPrimitives.WriteInt32LittleEndian(content, Request);
        BinaryPrimitives.WriteUInt32LittleEndian(content.AsSpan(EntryAt), Entry);
        content[SizeAt] = (byte)Size;
        return content;
    }

    public override string ToString() => $"{Request}";
}

public sealed record PictureGiven(int Request, byte[] Jpeg)
{
    public const int HeaderSize = 4;
    public const int MaxSize = HeaderSize + JpegWalk.MaxLarge;

    public static PictureGiven Read(byte[] content) => new(ContentMessage.RequestOf(content), content[HeaderSize..]);

    public override string ToString() => $"{Request}";
}
