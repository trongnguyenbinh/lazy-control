using System.Text.Json;

namespace LazyControl.Core;

public enum ContentArea { Albums, Photos }

public sealed record ContentAsk(int Request, ContentArea? Area, int Count, string? After = null, uint? Place = null, long? Before = null)
{
    public const int MaxSize = 1024;
    public const int MaxCount = 200;
    private const int MaxArea = 32;

    public static ContentAsk Read(byte[] content)
    {
        var fields = JsonFields.Of(content);
        var request = fields.Request();
        if (JsonFields.ValueOf<ContentArea>(fields.Text("area", MaxArea)) is not { } area) return new(request, null, 0);
        var ask = new ContentAsk(request, area, (int)fields.Number("count", 1, MaxCount), fields.TokenIfThere("after"));
        return area == ContentArea.Albums ? ask : ask with
        {
            Place = (uint?)fields.NumberIfThere("place", 1, uint.MaxValue),
            Before = fields.NumberIfThere("before", 0, DeviceNotice.MaxTime)
        };
    }

    public byte[] ToBytes() => PcJson.Write(new Fields(Request, JsonFields.NameOf(Area!.Value), Count, After, Place, Before));

    public override string ToString() => $"{Request}";

    private sealed record Fields(int Request, string Area, int Count, string? After, uint? Place, long? Before);
}

public sealed record AlbumEntry(uint Entry, string Name, int Count, uint? Cover = null)
{
    public override string ToString() => nameof(AlbumEntry);
}

public sealed record PhotoEntry(uint Entry, string Name, bool IsVideo, long Time, long? Size = null, int? Width = null, int? Height = null, int? Length = null)
{
    public override string ToString() => nameof(PhotoEntry);
}

public sealed class ContentPage
{
    public const int MaxSize = 262_144;
    private const int MaxName = 255;
    private const int MaxSide = 1_000_000;
    private const long MaxBytes = 9_007_199_254_740_991;
    private const string NoName = "?";
    private const string Photo = "photo";
    private const string Video = "video";
    private readonly IReadOnlyList<JsonFields> _items;

    private ContentPage(int request, IReadOnlyList<JsonFields> items, string? next)
    {
        Request = request;
        Next = next;
        _items = items;
    }

    public int Request { get; }
    public string? Next { get; }

    public static ContentPage Read(ReadOnlySpan<byte> content)
    {
        var fields = JsonFields.Of(content.ToArray());
        var items = fields.List("items").Select(JsonFields.Of).ToList();
        foreach (var item in items) EntryOf(item);
        return new(fields.Request(), items, fields.TokenIfThere("next"));
    }

    public void Check(ContentAsk ask)
    {
        if (ask.Area == ContentArea.Albums) Albums(ask);
        else Photos(ask);
    }

    public IReadOnlyList<AlbumEntry> Albums(ContentAsk ask) => Entries(ask, AlbumOf).DistinctBy(album => album.Entry).ToList();

    public IReadOnlyList<PhotoEntry> Photos(ContentAsk ask) => Entries(ask, PhotoOf).DistinctBy(photo => photo.Entry).ToList();

    public override string ToString() => $"{Request}";

    private List<T> Entries<T>(ContentAsk ask, Func<JsonFields, T?> read) where T : class =>
        _items.Count <= ask.Count ? _items.Select(read).OfType<T>().ToList() : throw JsonFields.Invalid();

    private static AlbumEntry AlbumOf(JsonFields item) => new(EntryOf(item), NameOf(item), (int)item.Number("count", 0, int.MaxValue),
        (uint?)item.NumberIfThere("cover", 1, uint.MaxValue));

    private static PhotoEntry? PhotoOf(JsonFields item)
    {
        var kind = item.Text("kind");
        if (kind is not (Photo or Video)) return null;
        if (item.Has("width") != item.Has("height")) throw JsonFields.Invalid();
        return new(EntryOf(item), NameOf(item), kind == Video, item.Number("time", 0, DeviceNotice.MaxTime), item.NumberIfThere("size", 0, MaxBytes),
            (int?)item.NumberIfThere("width", 1, MaxSide), (int?)item.NumberIfThere("height", 1, MaxSide),
            kind == Video ? (int?)item.NumberIfThere("length", 0, int.MaxValue) : null);
    }

    private static uint EntryOf(JsonFields item) => (uint)item.Number("entry", 1, uint.MaxValue);

    private static string NameOf(JsonFields item) => RemoteDevice.Clean(item.Text("name", MaxName), MaxName) is { Length: > 0 } name ? name : NoName;
}
