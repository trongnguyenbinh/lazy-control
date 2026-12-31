using System.Buffers.Binary;

namespace LazyControl.Core;

public enum ContentReason : byte { NotAllowed = 1, Gone = 2, Unreadable = 3, Locked = 4, TooMany = 5, Cancelled = 6, WrongKind = 7, LostPlace = 8 }

public readonly record struct ContentFailure(int Request, ContentReason Reason)
{
    public const int Size = 5;
    private const int ReasonAt = 4;

    public static ContentFailure Read(byte[] content) =>
        new(ContentMessage.RequestOf(content), (ContentReason)content[ReasonAt] is var reason && Enum.IsDefined(reason) ? reason : ContentReason.Unreadable);
}

internal static class ContentMessage
{
    public static bool Fits(PcMessageType type, long size) => type switch
    {
        PcMessageType.ContentState => size <= ContentState.MaxSize,
        PcMessageType.ContentOn or PcMessageType.ContentCancel => size == sizeof(int),
        PcMessageType.ContentAsk => size <= ContentAsk.MaxSize,
        PcMessageType.ContentPage => size <= ContentPage.MaxSize,
        PcMessageType.ContentFailed => size == ContentFailure.Size,
        PcMessageType.PictureAsk => size == PictureAsk.Length,
        PcMessageType.PictureGiven => size is > PictureGiven.HeaderSize and <= PictureGiven.MaxSize,
        PcMessageType.ContentChanged => size == 1,
        PcMessageType.ContentAct => size <= ContentAct.MaxSize,
        PcMessageType.ContentDone => size <= ContentDone.MaxSize,
        _ => false
    };

    public static object Read(PcMessageType type, byte[] content) => type switch
    {
        PcMessageType.ContentState => ContentState.Read(content),
        PcMessageType.ContentOn => LookOf(content),
        PcMessageType.ContentAsk => ContentAsk.Read(content),
        PcMessageType.ContentPage => ContentPage.Read(content),
        PcMessageType.ContentFailed => ContentFailure.Read(content),
        PcMessageType.ContentCancel => RequestOf(content),
        PcMessageType.PictureAsk => PictureAsk.Read(content),
        PcMessageType.PictureGiven => PictureGiven.Read(content),
        PcMessageType.ContentAct => ContentAct.Read(content),
        PcMessageType.ContentDone => ContentDone.Read(content),
        _ => type
    };

    public static int LookOf(byte[] content) => BinaryPrimitives.ReadInt32LittleEndian(content) is >= 0 and var look ? look : throw JsonFields.Invalid();

    public static int RequestOf(byte[] content) => BinaryPrimitives.ReadInt32LittleEndian(content) is > 0 and var request ? request : throw JsonFields.Invalid();
}
