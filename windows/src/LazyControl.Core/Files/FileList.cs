namespace LazyControl.Core;

public sealed class FileList
{
    public const int MaxItems = 100_000;
    private readonly List<FileItem> _items = [];
    private readonly Dictionary<string, bool> _paths = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<FileItem> Items => _items;
    public long TotalSize { get; private set; }

    public static async Task<FileList> ReadAsync(Func<int, Task<FileItems>> readPage)
    {
        var list = new FileList();
        while (true)
        {
            var page = await readPage(list.Items.Count).ConfigureAwait(false);
            if (!page.Items.All(list.TryAdd)) throw new InvalidDataException("The list is not allowed.");
            if (!page.More) return list;
        }
    }

    public bool TryAdd(FileItem item)
    {
        if (_items.Count == MaxItems || !item.IsValid || !FileNames.IsAllowed(item.Path) || item.Size > long.MaxValue - TotalSize) return false;
        if (FileNames.ParentOf(item.Path) is { } parent && !_paths.GetValueOrDefault(parent)) return false;
        if (!_paths.TryAdd(item.Path, item.IsFolder)) return false;
        _items.Add(item);
        TotalSize += item.Size ?? 0;
        return true;
    }
}
