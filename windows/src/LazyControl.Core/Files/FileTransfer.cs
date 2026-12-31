using Microsoft.Win32.SafeHandles;

namespace LazyControl.Core;

public enum FileTransferState { Waiting, Running, Paused, Done, Failed, Cancelled }

public enum FileTransferProblem { NoSpace, FileTooLarge, DiskFull, FolderUnavailable, InvalidList, Gone, FilesMissing, PathTooLong }

public delegate ValueTask WriteFile(SafeFileHandle file, ReadOnlyMemory<byte> content, long position, CancellationToken cancellationToken);

public sealed class FileTransfer(string id, string folder, Func<CancellationToken, Task<FileLink>> connect, WriteFile? write = null)
{
    private const int MaxPieces = 32;
    internal const int ReconnectMs = 50;
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);
    private readonly WriteFile _write = write ?? RandomAccess.WriteAsync;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly List<string> _missing = [];
    private readonly List<IncomingFile> _incoming = [];
    private TaskCompletionSource _resumed = Completed();
    private bool _pausedHere;
    private bool _pausedThere;
    private long _doneBytes;
    private int _waiting;
    private FileTransferState? _end;
    private volatile bool _isGone;
    private volatile FileList? _list;

    public event Action? DiskFilled;
    public event Action? Connected;

    public string Id => id;
    public string Folder => folder;
    public long TotalBytes => _list?.TotalSize ?? 0;
    public long DoneBytes => Interlocked.Read(ref _doneBytes);
    public FileTransferProblem? Problem { get; private set; }
    public IReadOnlyList<string> Published { get; private set; } = [];

    public bool PausedHere
    {
        get
        {
            lock (_gate) return _pausedHere;
        }
    }

    public IReadOnlyList<string> Missing
    {
        get
        {
            lock (_gate) return [.. _missing];
        }
    }

    public FileTransferState State
    {
        get
        {
            lock (_gate)
                return _end ?? (_pausedHere || _pausedThere ? FileTransferState.Paused
                    : Volatile.Read(ref _waiting) > 0 ? FileTransferState.Waiting : FileTransferState.Running);
        }
    }

    public void PauseHere(bool paused) => SetPaused(ref _pausedHere, paused);

    public void PauseThere(bool paused) => SetPaused(ref _pausedThere, paused);

    public void Cancel() => _ = _stop.CancelAsync();

    public void EndAsGone()
    {
        _isGone = true;
        Cancel();
    }

    public async Task<FileTransferState> RunAsync()
    {
        ReceivedFiles? files = null;
        try
        {
            var list = await ListAsync().ConfigureAwait(false);
            _list = list;
            Problem = ReceivedFiles.ProblemFor(folder, list);
            if (Problem is not null) return End(FileTransferState.Failed);
            files = ReceivedFiles.Create(folder, id);
            var options = new ParallelOptions { MaxDegreeOfParallelism = MaxPieces, CancellationToken = _stop.Token };
            await Parallel.ForEachAsync(PiecesOf(list, files), options, FetchAsync).ConfigureAwait(false);
            foreach (var file in _incoming) file.Dispose();
            Published = files.Publish(list.Items, _missing);
            if (Missing.Count == 0) return End(FileTransferState.Done);
            Problem = FileTransferProblem.FilesMissing;
            return End(FileTransferState.Failed);
        }
        catch (Exception error) when (error is OperationCanceledException || error is FileReadException && _stop.IsCancellationRequested)
        {
            Problem = _isGone ? FileTransferProblem.Gone : null;
            return End(_isGone ? FileTransferState.Failed : FileTransferState.Cancelled);
        }
        catch (InvalidDataException)
        {
            Problem = FileTransferProblem.InvalidList;
            return End(FileTransferState.Failed);
        }
        catch (FileReadException)
        {
            Problem = FileTransferProblem.Gone;
            return End(FileTransferState.Failed);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = FileTransferProblem.FolderUnavailable;
            return End(FileTransferState.Failed);
        }
        finally
        {
            foreach (var file in _incoming) file.Dispose();
            files?.Delete();
        }
    }

    private Task<FileList> ListAsync() =>
        FileList.ReadAsync(from => AskAsync(link => link.ListAsync(id, from, _stop.Token, WhenResumed), _stop.Token));

    private IEnumerable<Piece> PiecesOf(FileList list, ReceivedFiles files)
    {
        for (var index = 0; index < list.Items.Count; index++)
        {
            var item = list.Items[index];
            if (item.Size is not { } size)
            {
                files.AddFolder(item.Path);
                continue;
            }
            var file = new IncomingFile(files, item, index, _write);
            _incoming.Add(file);
            if (size == 0) yield return new(file, 0, 0);
            for (long position = 0; position < size && !file.HasFailed; position += FileReadRequest.MaxLength)
                yield return new(file, position, (int)Math.Min(FileReadRequest.MaxLength, size - position));
        }
    }

    private async ValueTask FetchAsync(Piece piece, CancellationToken cancellationToken)
    {
        if (piece.File.HasFailed) return;
        try
        {
            var content = piece.Length == 0
                ? ReadOnlyMemory<byte>.Empty
                : await AskAsync(link => link.ReadAsync(id, piece.File.Index, piece.Position, piece.Length, cancellationToken, WhenResumed),
                    cancellationToken).ConfigureAwait(false);
            await SaveAsync(piece, content, cancellationToken).ConfigureAwait(false);
            Interlocked.Add(ref _doneBytes, piece.Length);
        }
        catch (FileReadException error) when (error.Reason != FileReadReason.Gone)
        {
            if (!piece.File.Fail()) return;
            lock (_gate) _missing.Add(piece.File.Path);
        }
    }

    private async Task SaveAsync(Piece piece, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await piece.File.WriteAsync(content, piece.Position, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (IOException error) when (error.HResult is DiskFull or HandleDiskFull)
            {
                if (PauseForFullDisk()) DiskFilled?.Invoke();
                await WaitUntilResumedAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<T> AskAsync<T>(Func<FileLink, Task<T>> ask, CancellationToken cancellationToken)
    {
        while (true)
        {
            await WaitUntilResumedAsync(cancellationToken).ConfigureAwait(false);
            var link = await ConnectAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await ask(link).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                await Task.Delay(ReconnectMs, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<FileLink> ConnectAsync(CancellationToken cancellationToken)
    {
        var connecting = connect(cancellationToken);
        if (connecting.IsCompleted) return await connecting.ConfigureAwait(false);
        Interlocked.Increment(ref _waiting);
        try
        {
            return await connecting.ConfigureAwait(false);
        }
        finally
        {
            if (Interlocked.Decrement(ref _waiting) == 0) Connected?.Invoke();
        }
    }

    private Task WaitUntilResumedAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return WhenResumed().WaitAsync(cancellationToken);
    }

    private Task WhenResumed()
    {
        lock (_gate) return _resumed.Task;
    }

    private bool PauseForFullDisk()
    {
        lock (_gate)
        {
            Problem = FileTransferProblem.DiskFull;
            if (_pausedHere) return false;
            SetPaused(ref _pausedHere, true);
            return true;
        }
    }

    private void SetPaused(ref bool flag, bool paused)
    {
        lock (_gate)
        {
            if (flag == paused) return;
            flag = paused;
            if (paused)
            {
                if (_resumed.Task.IsCompleted) _resumed = new(TaskCreationOptions.RunContinuationsAsynchronously);
                return;
            }
            if (_pausedHere || _pausedThere) return;
            if (Problem == FileTransferProblem.DiskFull) Problem = null;
            _resumed.TrySetResult();
        }
    }

    private FileTransferState End(FileTransferState state)
    {
        lock (_gate) _end = state;
        return state;
    }

    private static TaskCompletionSource Completed()
    {
        var source = new TaskCompletionSource();
        source.SetResult();
        return source;
    }

    private readonly record struct Piece(IncomingFile File, long Position, int Length);

    private sealed class IncomingFile(ReceivedFiles files, FileItem item, int index, WriteFile write) : IDisposable
    {
        private readonly object _gate = new();
        private long _left = item.Size ?? 0;
        private int _writing;
        private SafeFileHandle? _handle;
        private bool _failed;

        public int Index => index;
        public string Path => item.Path;

        public bool HasFailed
        {
            get
            {
                lock (_gate) return _failed;
            }
        }

        public async Task WriteAsync(ReadOnlyMemory<byte> content, long position, CancellationToken cancellationToken)
        {
            SafeFileHandle handle;
            lock (_gate)
            {
                if (_failed) return;
                handle = _handle ??= files.AddFile(item.Path);
                _writing++;
            }
            var isWritten = false;
            try
            {
                await write(handle, content, position, cancellationToken).ConfigureAwait(false);
                isWritten = true;
            }
            finally
            {
                EndWrite(isWritten ? content.Length : 0, isWritten);
            }
        }

        public bool Fail()
        {
            lock (_gate)
            {
                if (_failed) return false;
                _failed = true;
                if (_writing == 0) Discard();
                return true;
            }
        }

        public void Dispose()
        {
            lock (_gate) _handle?.Dispose();
        }

        private void EndWrite(int length, bool isWritten)
        {
            lock (_gate)
            {
                _writing--;
                _left -= length;
                if (_writing > 0) return;
                if (_failed) Discard();
                else if (isWritten && _left == 0)
                {
                    Finish(_handle!);
                    _handle!.Dispose();
                }
            }
        }

        private void Finish(SafeFileHandle handle)
        {
            try
            {
                files.Finish(item, handle);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new FileReadException(FileReadReason.Unreadable);
            }
        }

        private void Discard()
        {
            if (_handle is null) return;
            _handle.Dispose();
            _handle = null;
            files.Remove(item.Path);
        }
    }
}
