using System.Buffers.Binary;

namespace LazyControl.Core;

public sealed class FileSource(Func<string, FileOffer?> find)
{
    private const int PageReserve = 256;

    public async Task<PcMessage> AnswerAsync(PcMessage request)
    {
        try
        {
            return request.Type == PcMessageType.List
                ? await ListAsync(request.AsList).ConfigureAwait(false)
                : await ReadAsync(request.AsRead).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Failed(request.Type == PcMessageType.List ? request.AsList.Request : request.AsRead.Request, FileReadReason.Unreadable);
        }
    }

    private static PcMessage Failed(uint request, FileReadReason reason) =>
        new(PcMessageType.ReadFailed, new FileReadFailure(request, reason).Write());

    private async Task<PcMessage> ListAsync(FileListRequest request)
    {
        if (find(request.Id) is not { } offer) return Failed(request.Request, FileReadReason.Gone);
        var all = (await offer.ListAsync().ConfigureAwait(false)).List.Items;
        var page = new List<FileItem>();
        var size = PageReserve;
        for (var index = request.From; index < all.Count; index++)
        {
            size += PcJson.Write(all[index]).Length + 1;
            if (size > FileItems.MaxSize) break;
            page.Add(all[index]);
        }
        return new(PcMessageType.Items, PcJson.Write(new FileItems(request.Request, page, request.From + page.Count < all.Count)));
    }

    private async Task<PcMessage> ReadAsync(FileReadRequest request)
    {
        if (find(request.Id) is not { } offer) return Failed(request.Request, FileReadReason.Gone);
        var listing = await offer.ListAsync().ConfigureAwait(false);
        if (request.Item >= listing.Files.Count || listing.List.Items[request.Item] is not { Size: { } size } item
            || request.Position > size - request.Length) throw new InvalidDataException("The piece is outside the file.");

        using var file = File.OpenHandle(listing.Files[request.Item], FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, FileOptions.Asynchronous);
        if (RandomAccess.GetLength(file) != size || Modified(file) != item.Modified) return Failed(request.Request, FileReadReason.Changed);
        var content = new byte[FileAnswer.HeaderSize + request.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(content, request.Request);
        for (var filled = 0; filled < request.Length;)
        {
            var read = await RandomAccess.ReadAsync(file, content.AsMemory(FileAnswer.HeaderSize + filled), request.Position + filled)
                .ConfigureAwait(false);
            if (read == 0) return Failed(request.Request, FileReadReason.Changed);
            filled += read;
        }
        return new(PcMessageType.Bytes, content);
    }

    private static long Modified(Microsoft.Win32.SafeHandles.SafeFileHandle file) =>
        Math.Max(0, new DateTimeOffset(File.GetLastWriteTimeUtc(file)).ToUnixTimeMilliseconds());
}
