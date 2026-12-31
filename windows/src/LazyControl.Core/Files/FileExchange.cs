namespace LazyControl.Core;

public enum FileExchangeState { Preparing, Offered, Waiting, Running, Paused, Done, Failed, Refused, Cancelled }

public sealed record FileExchangeInfo(int Number, string Address, string Name, int Count, bool IsIncoming, FileExchangeState State,
    long DoneBytes, long TotalBytes, bool PausedHere, FileTransferProblem? Problem, IReadOnlyList<string> Missing, int LeftOut)
{
    public bool CanPause { get; init; } = true;
    public bool HasFolder => IsIncoming && CanPause && State is FileExchangeState.Done or FileExchangeState.Failed;
    public bool IsEnded => State >= FileExchangeState.Done;
}

internal abstract class FileExchange(int number, string address, string id, string name, int count)
{
    public int Number => number;
    public string Address => address;
    public string Id => id;
    public FileExchangeState? End { get; protected set; }
    public bool IsHidden { get; set; }
    public bool IsOpen => End is null;
    public abstract bool PausedHere { get; }
    public abstract FileExchangeInfo Info { get; }

    public abstract void Pause(bool paused, bool isHere);

    public bool TryEnd(FileExchangeState end)
    {
        if (!IsOpen) return false;
        End = end;
        return true;
    }

    protected FileExchangeInfo Describe(bool isIncoming, FileExchangeState state, long done, long total, FileTransferProblem? problem,
        IReadOnlyList<string> missing, int leftOut) =>
        new(number, address, name, count, isIncoming, state, done, total, PausedHere, problem, missing, leftOut);
}

internal sealed class OutgoingFiles(int number, FileOffer offer, OwnShelfEntry? shelf = null)
    : FileExchange(number, offer.Receiver, offer.Id, offer.Name, offer.Paths.Count)
{
    private long _served;
    private long _lastRequest;
    private bool _pausedHere;
    private bool _pausedThere;
    private FileOffer.Listing? _listing;
    private object? _cancelledSession;
    private bool _isFailedByCancel;

    public FileOffer Offer => offer;
    public OwnShelfEntry? Shelf => shelf;
    public bool IsOffered { get; set; }
    public bool IsKnownThere { get; set; }
    public bool IsRepeat => offer.Kind == FileOfferKind.Send ? IsKnownThere : IsOffered;
    public bool IsAccepted { get; set; }
    public bool IsConnected { get; set; } = true;
    public bool IsCopy => offer.Kind == FileOfferKind.Copy;
    public bool IsReplaced { get; set; }
    public bool IsPrepared => IsCopy || _listing is not null;
    public TimeSpan Idle => TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref _lastRequest));
    public override bool PausedHere => _pausedHere;

    public override FileExchangeInfo Info
    {
        get
        {
            var total = _listing?.List.TotalSize ?? 0;
            var done = End == FileExchangeState.Done ? total : Math.Min(Interlocked.Read(ref _served), total);
            var problem = End == FileExchangeState.Failed && _listing?.List.Items.Count == 0 ? FileTransferProblem.FilesMissing : (FileTransferProblem?)null;
            return Describe(false, State, done, total, problem, [], _listing?.LeftOut ?? 0);
        }
    }

    private FileExchangeState State =>
        End ?? (!IsPrepared ? FileExchangeState.Preparing
            : !IsConnected ? FileExchangeState.Waiting
            : _pausedHere || _pausedThere ? FileExchangeState.Paused
            : IsAccepted ? FileExchangeState.Running : FileExchangeState.Offered);

    public void Prepared(FileOffer.Listing listing) => _listing = listing;

    public void Requested() => Interlocked.Exchange(ref _lastRequest, Environment.TickCount64);

    public void Served(int length) => Interlocked.Add(ref _served, length);

    public void AwaitResult(object session) => _cancelledSession = session;

    public void AnsweredGone() => _isFailedByCancel = _cancelledSession is not null;

    public void ResultArrived(FileOfferState state, object? session)
    {
        if (_cancelledSession is null || _cancelledSession != session || state is not (FileOfferState.Done or FileOfferState.Failed)) return;
        _cancelledSession = null;
        if (state == FileOfferState.Done) End = FileExchangeState.Done;
        else if (!_isFailedByCancel) End = FileExchangeState.Failed;
    }

    public override void Pause(bool paused, bool isHere)
    {
        if (isHere) _pausedHere = paused;
        else _pausedThere = paused;
    }
}

internal sealed class IncomingFiles(int number, string address, FileOfferMessage offer, string name, FileTransfer transfer)
    : FileExchange(number, address, offer.Id, name, offer.Count)
{
    public FileTransfer Transfer => transfer;
    public bool IsFromShelf => offer.Kind == FileOfferKind.Shelf;
    public Task Running { get; set; } = Task.CompletedTask;
    public bool IsConfirmed { get; set; } = true;
    public override bool PausedHere => transfer.PausedHere;

    public override FileExchangeInfo Info => Describe(true, End ?? State, transfer.DoneBytes, transfer.TotalBytes, transfer.Problem,
        transfer.Missing, 0);

    private FileExchangeState State => transfer.State switch
    {
        FileTransferState.Paused => FileExchangeState.Paused,
        FileTransferState.Waiting => FileExchangeState.Waiting,
        _ => FileExchangeState.Running
    };

    public override void Pause(bool paused, bool isHere)
    {
        if (isHere) transfer.PauseHere(paused);
        else transfer.PauseThere(paused);
    }
}
