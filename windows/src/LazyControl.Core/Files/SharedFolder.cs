namespace LazyControl.Core;

public sealed class SharedFolder : IDisposable
{
    public const string Name = "Lazy Control Shared";
    private const int MaxDevices = 32;
    private const int MaxPaths = 1000;
    private static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);
    private readonly SharedFolderStore _store;
    private readonly IShareSystem _system;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly HashSet<string> _refusedPasswords = [];
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private SharedFolderState _state;
    private IReadOnlyList<string> _links = [];
    private IReadOnlyList<string> _unchanged = [];
    private Applied? _applied;
    private Task _work = Task.CompletedTask;
    private CancellationTokenSource _interrupt = new();
    private ITimer? _retry;
    private string? _checked;
    private bool _isOn;
    private bool _isWatched = true;
    private bool _isSaved = true;
    private bool _isWorking;
    private bool _hasWork;
    private bool _mustWrite;
    private bool _hasProblem;
    private bool _isDisposed;

    public SharedFolder(SharedFolderStore store, IShareSystem system, bool isOn, TimeProvider clock)
    {
        _store = store;
        _system = system;
        _clock = clock;
        _isOn = isOn;
        _state = store.Load();
        Start();
    }

    public event Action? Changed;

    public string? Folder
    {
        get { lock (_gate) return _state.Folder; }
    }

    public IReadOnlyList<SharedDevice> Devices
    {
        get { lock (_gate) return _state.Devices.Where(device => device.Right is not null).ToList(); }
    }

    public IReadOnlyList<string> Links
    {
        get { lock (_gate) return _links; }
    }

    public IReadOnlyList<string> Unchanged
    {
        get { lock (_gate) return _unchanged; }
    }

    public bool NeedsSetup
    {
        get { lock (_gate) return _state.NeedsSetup; }
    }

    public bool HasProblem
    {
        get { lock (_gate) return _hasProblem || !_isWatched; }
    }

    public bool IsWorking
    {
        get { lock (_gate) return _isWorking; }
    }

    public ShareAccess? AccessFor(string pcId)
    {
        lock (_gate)
        {
            if (!IsOpen || _state.Folder is not { } folder || _state.SharedAt != folder || _checked != folder) return null;
            var device = _state.Devices.FirstOrDefault(each => each.PcId == pcId && each is { Right: not null, HasAccount: true });
            return device is not null && _applied?.RightOf(folder, device.Account) is { } right ? new(right, device.Account, device.Password) : null;
        }
    }

    public void SetFolder(string folder)
    {
        if (!SharePlace.IsSharedFolder(folder)) throw new ArgumentException("The app cannot have made this folder.", nameof(folder));
        Update(state => state.At(folder));
    }

    public void SetRight(string pcId, string name, FolderRight? right)
    {
        if (!SharedDevice.IsPcId(pcId)) throw new ArgumentException("This is no paired PC.", nameof(pcId));
        Update(state =>
        {
            var known = state.Devices.FirstOrDefault(device => device.PcId == pcId);
            if (right is null) return known?.Right is null ? state : state.Change(known.Account, device => device.TakenAway());
            return known is null ? Add(state, name, pcId, right.Value)
                : known.Right is null ? With(state, known with { Right = right })
                : state.With(known with { Right = right });
        });
    }

    public void AddDevice(string name, FolderRight right) => Update(state => Add(state, name, null, right));

    public void SetDeviceRight(string account, FolderRight right) =>
        Update(state => state.Active(account) is { } device ? state.With(device with { Right = right }) : state);

    public void Remove(string account) =>
        Update(state => state.Active(account) is null ? state : state.Change(account, device => device.TakenAway()));

    public void RemoveAll() => Update(state => state.ChangeAll(device => device.Right is null ? device : device.TakenAway()));

    public void RenewPassword(string account) => Update(state =>
    {
        _refusedPasswords.Remove(account);
        return state.Active(account) is null ? state : state.Change(account, device => device.Renewed());
    });

    public void SetOn(bool isOn)
    {
        lock (_gate)
        {
            if (_isOn == isOn) return;
            _isOn = isOn;
            Start(interrupts: true);
        }
        Changed?.Invoke();
    }

    public void SetWatched(bool isWatched)
    {
        lock (_gate)
        {
            if (_isWatched == isWatched) return;
            _isWatched = isWatched;
            Start(interrupts: true);
        }
        Changed?.Invoke();
    }

    public void CheckAgain(string? path = null)
    {
        lock (_gate)
        {
            if (_state.Folder is not { } folder) return;
            var isWhole = path is null || _paths.Count >= MaxPaths || _paths.Contains(folder);
            if (isWhole) _paths.Clear();
            _paths.Add(isWhole ? folder : path!);
            Start();
        }
    }

    public ShareSetupPlan PlanSetup()
    {
        lock (_gate)
            return new(_state.Folder ?? throw new InvalidOperationException("No folder is chosen."),
                _state.Devices.Where(device => device.Right is not null).Select(device => device.WantedAccount).ToList());
    }

    public void SetupDone(ShareSetupPlan plan) => Update(state =>
    {
        _refusedPasswords.Clear();
        _mustWrite = true;
        return state.SetUp(plan);
    });

    public void SetupRemoved() => Update(state => state.WithoutSetup());

    public Task Settled()
    {
        lock (_gate) return _work;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _isDisposed = true;
            _interrupt.Cancel();
            _retry?.Dispose();
        }
        Changed = null;
        Task.WaitAny([_work], CloseLimit);
    }

    private static SharedFolderState Add(SharedFolderState state, string name, string? pcId, FolderRight right) =>
        With(state, SharedDevice.Create(name, pcId, right, state.Devices.Select(device => device.Account)));

    private static SharedFolderState With(SharedFolderState state, SharedDevice device) =>
        state.Devices.Count(other => other.Right is not null) < MaxDevices
            ? state.With(device)
            : throw new InvalidOperationException("Too many devices have access.");

    private void Update(Func<SharedFolderState, SharedFolderState> change)
    {
        try
        {
            lock (_gate)
            {
                var next = change(_state);
                if (ReferenceEquals(next, _state)) return;
                if (next.Folder != _state.Folder) (_checked, _links, _unchanged) = (null, [], []);
                _state = next;
                try
                {
                    Save();
                }
                finally
                {
                    Start(interrupts: true);
                }
            }
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    private void Save()
    {
        _isSaved = false;
        _store.Save(_state);
        _isSaved = true;
    }

    private bool IsOpen => _isOn && _isWatched && _links.Count == 0;

    private void Start(bool interrupts = false)
    {
        if (_isDisposed) return;
        _hasWork = true;
        if (interrupts) _interrupt.Cancel();
        if (_isWorking) return;
        _isWorking = true;
        _work = Task.Run(Work);
    }

    private void Work()
    {
        while (true)
        {
            CancellationToken stop;
            lock (_gate)
            {
                if (!_hasWork || _isDisposed)
                {
                    _isWorking = false;
                    break;
                }
                _hasWork = false;
                _interrupt = new();
                stop = _interrupt.Token;
            }
            var before = Shown();
            var hasPasswords = Try(ChangePasswords);
            var hasFolders = (Try(() => CloseOldFolders(stop)) & Try(() => WriteAndCheck(stop))) || stop.IsCancellationRequested;
            lock (_gate)
            {
                _hasProblem = !hasPasswords || !hasFolders;
                if (!hasFolders || !_isSaved || !_isWatched) RetryLater();
            }
            if (Shown() != before) Try(Raise);
        }
        Try(Raise);
    }

    private (object, object, object?, object?, object, bool) Shown()
    {
        lock (_gate) return (_links, _unchanged, _applied, _checked, _state, _hasProblem);
    }

    private bool Raise()
    {
        Changed?.Invoke();
        return true;
    }

    private void RetryLater()
    {
        if (_isDisposed || _retry is not null) return;
        _retry = _clock.CreateTimer(_ => Retry(), null, RetryAfter, Timeout.InfiniteTimeSpan);
    }

    private void Retry()
    {
        lock (_gate)
        {
            _retry?.Dispose();
            _retry = null;
            Start();
        }
    }

    private static bool Try(Func<bool> step)
    {
        try
        {
            return step();
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool ChangePasswords()
    {
        List<SharedDevice> waiting;
        lock (_gate)
        {
            if (!_isSaved) Save();
            waiting = _state.Devices.Where(device => device is { HasAccount: true, NewPassword: not null }).ToList();
        }
        var isDone = true;
        foreach (var device in waiting)
        {
            lock (_gate)
            {
                if (_refusedPasswords.Contains(device.Account))
                {
                    isDone = false;
                    continue;
                }
            }
            var isChanged = Try(() =>
            {
                _system.ChangePassword(device.Account, device.Password, device.NewPassword!);
                return true;
            });
            lock (_gate)
            {
                if (isChanged)
                {
                    _state = _state.Change(device.Account, each => each.PasswordChanged(device.NewPassword!));
                    Save();
                }
                else
                {
                    _refusedPasswords.Add(device.Account);
                    isDone = false;
                }
            }
        }
        return isDone;
    }

    private bool CloseOldFolders(CancellationToken stop)
    {
        IReadOnlyList<string> folders;
        lock (_gate) folders = _state.ToClose;
        var isDone = true;
        foreach (var folder in folders)
        {
            if (!Try(() => Close(folder, stop)))
            {
                isDone = false;
                continue;
            }
            lock (_gate)
            {
                if (_state.Folder == folder) _applied = null;
                _state = _state with { ToClose = [.. _state.ToClose.Where(each => each != folder)] };
                Save();
            }
        }
        return isDone;
    }

    private bool Close(string folder, CancellationToken stop)
    {
        try
        {
            _system.WriteAccess(folder, []);
            return _system.Check(folder, folder, stop).Unchanged.Count == 0;
        }
        catch (Exception error) when (error is DirectoryNotFoundException or InvalidDataException)
        {
            return true;
        }
    }

    private bool WriteAndCheck(CancellationToken stop)
    {
        string folder;
        List<string> paths;
        Applied wanted;
        bool mustWrite;
        lock (_gate)
        {
            if (_state.Folder is null) return true;
            folder = _state.Folder;
            wanted = Wanted(folder);
            mustWrite = _mustWrite || _applied?.IsSame(wanted) != true;
            _mustWrite = false;
            paths = mustWrite || _checked != folder || _paths.Contains(folder) ? [folder] : [.. _paths];
            _paths.Clear();
        }
        try
        {
            if (mustWrite) Write(wanted);
            foreach (var path in paths) Keep(folder, path, _system.Check(folder, path, stop));
        }
        catch (OperationCanceledException)
        {
            lock (_gate) _paths.UnionWith(paths);
            return true;
        }
        catch (Exception)
        {
            lock (_gate) (_applied, _checked) = (null, null);
            return false;
        }
        lock (_gate) _hasWork |= _state.Folder is { } now && _applied?.IsSame(Wanted(now)) != true;
        return true;
    }

    private void Write(Applied wanted)
    {
        var missing = _system.WriteAccess(wanted.Folder, wanted.Rights);
        lock (_gate)
        {
            _applied = wanted with { Rights = [.. wanted.Rights.Where(right => !missing.Contains(right.Account))] };
            if (missing.Count == 0) return;
            _state = _state.ChangeAll(device => missing.Contains(device.Account) ? device.WithoutAccount() : device);
            Save();
        }
    }

    private Applied Wanted(string folder) => new(folder, IsOpen && _checked == folder
        ? _state.Devices.Where(device => device is { Right: not null, HasAccount: true })
            .Select(device => new ShareRight(device.Account, device.Right!.Value)).ToList()
        : []);

    private void Keep(string folder, string path, FolderFindings found)
    {
        lock (_gate)
        {
            if (_state.Folder != folder) return;
            _links = Merge(_links, path, found.Links);
            _unchanged = Merge(_unchanged, path, found.Unchanged);
            if (path == folder) _checked = folder;
        }
    }

    private static IReadOnlyList<string> Merge(IReadOnlyList<string> known, string path, IReadOnlyList<string> found)
    {
        var merged = known.Where(each => !SharePlace.IsInside(each, path)).Union(found).ToList();
        return merged.SequenceEqual(known) ? known : merged;
    }

    private sealed record Applied(string Folder, IReadOnlyList<ShareRight> Rights)
    {
        public bool IsSame(Applied other) => Folder == other.Folder && Rights.SequenceEqual(other.Rights);

        public FolderRight? RightOf(string folder, string account) =>
            Folder == folder ? Rights.FirstOrDefault(right => right.Account == account)?.Right : null;
    }
}
