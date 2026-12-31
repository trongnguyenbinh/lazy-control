namespace LazyControl.Core;

public sealed class RemoteFiles
{
    public const int MaxPathLength = 259;
    private static readonly TimeSpan LinkLimit = TimeSpan.FromSeconds(30);
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _listing = new(1);
    private readonly Func<CancellationToken, Task<FileLink>> _connect;
    private readonly Func<RemoteFiles, FilePaste> _begin;
    private readonly object _gate = new();
    private FilePaste? _paste;
    private volatile FileList? _list;
    private int _isReported;

    internal RemoteFiles(string address, FileOfferMessage offer, Func<CancellationToken, Task<FileLink>> connect, Func<RemoteFiles, FilePaste> begin)
    {
        Address = address;
        Id = offer.Id;
        Name = offer.ShownName;
        Count = offer.Count;
        _connect = connect;
        _begin = begin;
    }

    public string Address { get; }
    public string Id { get; }
    public string Name { get; }
    public int Count { get; }
    public bool IsBusy { get; set; }
    public bool IsCurrent => !IsReplaced && !_stop.IsCancellationRequested;
    internal bool IsReplaced { get; set; }
    internal bool IsConfirmed { get; set; } = true;
    internal bool IsOpen => !_stop.IsCancellationRequested;
    internal long TotalSize => _list?.TotalSize ?? 0;

    internal event Action<FileTransferProblem>? Refused;

    public IReadOnlyList<FileItem> List()
    {
        lock (_gate)
            if (_paste is { IsOpen: false }) _paste = null;
        Interlocked.Exchange(ref _isReported, 0);
        return Task.Run(ListAsync).GetAwaiter().GetResult().Items;
    }

    public Stream Open(int index)
    {
        if (_list is not { } list || index < 0 || index >= list.Items.Count) throw new IOException("The file is not in the list.");
        FilePaste paste;
        lock (_gate) paste = _paste ??= _begin(this);
        return new RemoteFileStream(paste, list.Items[index].Size ?? 0, (position, length) => ReadAsync(index, position, length));
    }

    public void Finish(bool succeeded)
    {
        lock (_gate) _paste?.Finish(succeeded);
    }

    internal void Close() => _stop.CancelAsync();

    private async Task<FileList> ListAsync()
    {
        await _listing.WaitAsync(_stop.Token).ConfigureAwait(false);
        try
        {
            var list = _list ?? await FileList.ReadAsync(from => AskAsync(link => link.ListAsync(Id, from, _stop.Token))).ConfigureAwait(false);
            if (list.Items.Count == 0 || list.Items.Any(item => item.Path.Length > MaxPathLength))
            {
                Refused?.Invoke(list.Items.Count == 0 ? FileTransferProblem.FilesMissing : FileTransferProblem.PathTooLong);
                throw new IOException("The files cannot be pasted.");
            }
            return _list = list;
        }
        catch (FileReadException)
        {
            Refused?.Invoke(FileTransferProblem.FilesMissing);
            throw;
        }
        catch (InvalidDataException)
        {
            Refused?.Invoke(FileTransferProblem.InvalidList);
            throw;
        }
        finally
        {
            _listing.Release();
        }
    }

    private async Task<ReadOnlyMemory<byte>> ReadAsync(int index, long position, int length)
    {
        try
        {
            return await AskAsync(link => link.ReadAsync(Id, index, position, length, _stop.Token)).ConfigureAwait(false);
        }
        catch (FileReadException)
        {
            if (Interlocked.Exchange(ref _isReported, 1) == 0) Refused?.Invoke(FileTransferProblem.FilesMissing);
            throw;
        }
    }

    private async Task<T> AskAsync<T>(Func<FileLink, Task<T>> ask)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        while (true)
        {
            limit.CancelAfter(LinkLimit);
            var link = await _connect(limit.Token).ConfigureAwait(false);
            limit.CancelAfter(Timeout.InfiniteTimeSpan);
            try
            {
                return await ask(link).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                await Task.Delay(FileTransfer.ReconnectMs, _stop.Token).ConfigureAwait(false);
            }
        }
    }
}
