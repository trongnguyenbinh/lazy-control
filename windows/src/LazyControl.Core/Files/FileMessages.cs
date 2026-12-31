using System.Buffers.Binary;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

[JsonConverter(typeof(JsonStringEnumConverter<FileOfferKind>))]
public enum FileOfferKind
{
    [JsonStringEnumMemberName("send")] Send,
    [JsonStringEnumMemberName("copy")] Copy,
    [JsonStringEnumMemberName("drag")] Drag,
    [JsonStringEnumMemberName("shelf")] Shelf
}

[JsonConverter(typeof(JsonStringEnumConverter<FileOfferState>))]
public enum FileOfferState
{
    [JsonStringEnumMemberName("accepted")] Accepted,
    [JsonStringEnumMemberName("refused")] Refused,
    [JsonStringEnumMemberName("paused")] Paused,
    [JsonStringEnumMemberName("running")] Running,
    [JsonStringEnumMemberName("done")] Done,
    [JsonStringEnumMemberName("failed")] Failed,
    [JsonStringEnumMemberName("cancelled")] Cancelled,
    [JsonStringEnumMemberName("replaced")] Replaced,
    [JsonStringEnumMemberName("gone")] Gone
}

public enum FileReadReason : byte { Gone = 1, Changed = 2, Unreadable = 3 }

public static class FileOfferId
{
    public const int Size = 16;

    public static bool IsValid(string? id) => id is { Length: Size * 2 } && id.All(char.IsAsciiHexDigitLower);
}

public sealed record FileOfferMessage(string Id, FileOfferKind Kind, int Count, string Name, bool Again)
{
    private const int MaxNameLength = 255;
    private const string NoName = "?";

    [System.Text.Json.Serialization.JsonIgnore]
    public string ShownName => RemoteDevice.Clean(Name, MaxNameLength) is { Length: > 0 } name ? name : NoName;

    public FileOfferMessage Checked() =>
        FileOfferId.IsValid(Id) && Enum.IsDefined(Kind) && Count is > 0 and <= FileList.MaxItems && Name is not null
            ? this
            : throw new InvalidDataException("The offer is not valid.");
}

public sealed record FileStateMessage(string Id, FileOfferState State)
{
    public FileStateMessage Checked() => FileOfferId.IsValid(Id) && Enum.IsDefined(State)
        ? this
        : throw new InvalidDataException("The state of the offer is not valid.");
}

public sealed record FileListRequest(uint Request, string Id, int From)
{
    public FileListRequest Checked() => FileOfferId.IsValid(Id) && From is >= 0 and <= FileList.MaxItems
        ? this
        : throw new InvalidDataException("The request for a list is not valid.");
}

public sealed record FileItem(string Path, long? Size, long Modified, int? Zone)
{
    public const int InternetZone = 3;
    public const int RestrictedZone = 4;
    private const long LatestTime = 253_402_300_799_999;

    [JsonIgnore]
    public bool IsFolder => Size is null;

    [JsonIgnore]
    public bool IsValid => Path is not null && Size is null or >= 0 && Modified is >= 0 and <= LatestTime && Zone is null or InternetZone or RestrictedZone;

    [JsonIgnore]
    public int ReceivedZone => Zone ?? InternetZone;

    [JsonIgnore]
    public DateTime ModifiedUtc => DateTimeOffset.FromUnixTimeMilliseconds(Modified).UtcDateTime;
}

public sealed record FileItems(uint Request, IReadOnlyList<FileItem> Items, bool More)
{
    public const int MaxSize = 262_144;

    public FileItems Checked() => Items is not null && (Items.Count > 0 || !More) && Items.All(item => item is { IsValid: true })
        ? this
        : throw new InvalidDataException("The list is not valid.");
}

public readonly record struct FileReadRequest(uint Request, string Id, int Item, long Position, int Length)
{
    public const int MaxLength = 1_048_576;
    public const int Size = 36;
    private const int IdAt = 4, ItemAt = 20, PositionAt = 24, LengthAt = 32;

    public static FileReadRequest Read(ReadOnlySpan<byte> content)
    {
        var item = BinaryPrimitives.ReadUInt32LittleEndian(content[ItemAt..]);
        var position = BinaryPrimitives.ReadUInt64LittleEndian(content[PositionAt..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(content[LengthAt..]);
        if (item >= FileList.MaxItems || position > long.MaxValue || length is 0 or > MaxLength)
            throw new InvalidDataException("The request for a piece of a file is not valid.");
        return new(BinaryPrimitives.ReadUInt32LittleEndian(content), Convert.ToHexStringLower(content.Slice(IdAt, FileOfferId.Size)),
            (int)item, (long)position, (int)length);
    }

    public byte[] Write()
    {
        var content = new byte[Size];
        BinaryPrimitives.WriteUInt32LittleEndian(content, Request);
        Convert.FromHexString(Id).CopyTo(content, IdAt);
        BinaryPrimitives.WriteUInt32LittleEndian(content.AsSpan(ItemAt), (uint)Item);
        BinaryPrimitives.WriteUInt64LittleEndian(content.AsSpan(PositionAt), (ulong)Position);
        BinaryPrimitives.WriteUInt32LittleEndian(content.AsSpan(LengthAt), (uint)Length);
        return content;
    }
}

public readonly record struct FileAnswer(uint Request, ReadOnlyMemory<byte> Content)
{
    public const int HeaderSize = 4;

    public static FileAnswer Read(byte[] content) =>
        new(BinaryPrimitives.ReadUInt32LittleEndian(content), content.AsMemory(HeaderSize));
}

public readonly record struct FileReadFailure(uint Request, FileReadReason Reason)
{
    public const int Size = 5;

    public static FileReadFailure Read(ReadOnlySpan<byte> content) => Enum.IsDefined((FileReadReason)content[Size - 1])
        ? new(BinaryPrimitives.ReadUInt32LittleEndian(content), (FileReadReason)content[Size - 1])
        : throw new InvalidDataException("The reason is not known.");

    public byte[] Write()
    {
        var content = new byte[Size];
        BinaryPrimitives.WriteUInt32LittleEndian(content, Request);
        content[Size - 1] = (byte)Reason;
        return content;
    }
}
