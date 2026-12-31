using System.ComponentModel;

namespace LazyControl.Core;

public sealed class ShareGuard : IDisposable
{
    private const int BufferBytes = 64 * 1024;
    private readonly SharedFolder _shared;
    private readonly object _gate = new();
    private List<FileSystemWatcher> _watchers = [];
    private string? _watched;
    private bool _isDisposed;

    public ShareGuard(SharedFolder shared)
    {
        _shared = shared;
        _shared.Changed += Follow;
        Follow();
    }

    public void Dispose()
    {
        _shared.Changed -= Follow;
        lock (_gate)
        {
            _isDisposed = true;
            Stop();
        }
    }

    private void Follow()
    {
        bool isWatched;
        lock (_gate)
        {
            var folder = _shared.Folder;
            if (_isDisposed || _watched is not null && _watched == folder) return;
            Stop();
            isWatched = folder is null || Watch(folder);
            _shared.SetWatched(isWatched);
        }
        if (isWatched) _shared.CheckAgain();
    }

    private void Stop()
    {
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers = [];
        _watched = null;
    }

    private bool Watch(string folder)
    {
        try
        {
            _watchers.Add(OfContent(folder));
            _watchers.Add(OfFolder(folder));
            foreach (var watcher in _watchers) watcher.EnableRaisingEvents = true;
            _watched = folder;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
        {
            Stop();
            return false;
        }
    }

    private FileSystemWatcher OfFolder(string folder)
    {
        var watcher = new FileSystemWatcher(Path.GetDirectoryName(folder)!, Path.GetFileName(folder)) { NotifyFilter = NotifyFilters.DirectoryName };
        watcher.Created += (_, _) => Restart(watcher);
        watcher.Deleted += (_, _) => Restart(watcher);
        watcher.Renamed += (_, _) => Restart(watcher);
        watcher.Error += (_, _) => Restart(watcher);
        return watcher;
    }

    private FileSystemWatcher OfContent(string folder)
    {
        var watcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = true, InternalBufferSize = BufferBytes,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes
        };
        watcher.Created += (_, change) => _shared.CheckAgain(change.FullPath);
        watcher.Changed += (_, change) => _shared.CheckAgain(change.FullPath);
        watcher.Deleted += (_, change) => _shared.CheckAgain(change.FullPath);
        watcher.Renamed += (_, change) =>
        {
            _shared.CheckAgain(change.OldFullPath);
            _shared.CheckAgain(change.FullPath);
        };
        watcher.Error += (_, _) => Restart(watcher);
        return watcher;
    }

    private void Restart(FileSystemWatcher source)
    {
        lock (_gate)
        {
            if (_isDisposed || !_watchers.Contains(source)) return;
            Stop();
        }
        Follow();
    }
}
