using System.Net.Sockets;

namespace LazyControl.Core;

public sealed class FileSharing : IDisposable
{
    private const int MaxOpenSends = 100;
    private const int MaxShelf = 100;
    private const int MaxEnded = 1000;
    private const int MaxCopies = 100;
    private static readonly TimeSpan PasteLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan BusyPasteLimit = TimeSpan.FromHours(1);
    private static readonly TimeSpan PasteCheck = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ServingInterval = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan ConfirmLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(2);
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly Func<string> _folder;
    private readonly object _gate = new();
    private readonly Dictionary<string, Peer> _peers = [];
    private readonly Dictionary<string, TaskCompletionSource<FileLink>> _links = [];
    private readonly List<FileExchange> _exchanges = [];
    private readonly List<OwnShelfEntry> _ownShelf = [];
    private readonly List<PeerShelfEntry> _peerShelf = [];
    private readonly List<RemoteFiles> _copies = [];
    private int _lastNumber;

    public FileSharing(IPcPort port, DeviceProfileStore profiles, Func<string> folder)
    {
        _port = port;
        _profiles = profiles;
        _folder = folder;
        port.OpenFiles = Open;
        port.Connected += Greet;
        port.DevicesChanged += ForgetLost;
        port.Received += Handle;
        profiles.Changed += EndForbidden;
    }

    public bool IsOn { get; private set; }

    public IReadOnlyList<RemoteDevice> Receivers
    {
        get
        {
            var devices = _port.Devices;
            lock (_gate) return devices.Where(device => CanSend(device.Address)).ToList();
        }
    }

    public IReadOnlyList<FileExchangeInfo> Exchanges
    {
        get
        {
            lock (_gate) return _exchanges.Where(exchange => !exchange.IsHidden).Reverse().Select(exchange => exchange.Info).ToList();
        }
    }

    public IReadOnlyList<FileShelfInfo> Shelf
    {
        get
        {
            lock (_gate)
                return
                [
                    .. _peerShelf.Where(entry => entry.IsOpen && MaySend(entry.Address))
                        .Select(entry => new FileShelfInfo(entry.Number, entry.Address, entry.Name, entry.Count, FetchOf(entry) is not null)),
                    .. _ownShelf.Select(entry => new FileShelfInfo(entry.Number, null, entry.Name, entry.Paths.Count, false))
                ];
        }
    }

    public event Action? Changed;
    public event Action<RemoteFiles>? CopyArrived;
    public event Action? CopyEnded;
    public event Action? Serving;
    public event Action<StatusMessage>? Notice;

    public void SetOn(bool on)
    {
        List<string> addresses;
        lock (_gate)
        {
            if (IsOn == on) return;
            IsOn = on;
            addresses = [.. _peers.Keys];
            foreach (var address in addresses)
            {
                if (!on) StopSharing(address);
                Post(address, PcMessageType.FilesOn, new[] { on ? (byte)1 : (byte)0 });
                if (on) StartSharing(address);
            }
            if (!on)
            {
                EndAll(_ => true);
                _ownShelf.Clear();
            }
            foreach (var address in addresses) _port.SetFiles(address, _peers[address].IsSharing);
        }
        CopyEnded?.Invoke();
        Changed?.Invoke();
    }

    public bool Send(string address, IReadOnlyList<string> paths)
    {
        OutgoingFiles outgoing;
        lock (_gate)
        {
            if (paths.Count is 0 or > FileList.MaxItems || !CanSend(address)) return false;
            outgoing = new(++_lastNumber, new(address, FileOfferKind.Send, paths));
            if (OpenOf<OutgoingFiles>(address).Count(open => open.Offer.Kind == FileOfferKind.Send) >= MaxOpenSends) outgoing.TryEnd(FileExchangeState.Refused);
            Add(outgoing);
        }
        _ = PrepareAsync(outgoing);
        Changed?.Invoke();
        return true;
    }

    public bool HasCopied
    {
        get
        {
            lock (_gate) return OwnCopies.Any();
        }
    }

    public void Copied(IReadOnlyList<string> paths)
    {
        lock (_gate)
        {
            foreach (var outgoing in OwnCopies.ToList())
            {
                outgoing.IsReplaced = true;
                Post(outgoing, FileOfferState.Replaced);
                _ = EndReplacedAsync(outgoing);
            }
            if (paths.Count is 0 or > FileList.MaxItems) return;
            foreach (var address in _peers.Keys.Where(address => CanSend(address) && MayGetCopies(address)))
            {
                var outgoing = new OutgoingFiles(++_lastNumber, new(address, FileOfferKind.Copy, paths)) { IsHidden = true };
                Add(outgoing);
                Offer(outgoing);
            }
        }
    }

    public void DropCopies()
    {
        lock (_gate) EndCopies(_ => true);
        CopyEnded?.Invoke();
        Changed?.Invoke();
    }

    public bool Shelve(IReadOnlyList<string> paths)
    {
        lock (_gate)
        {
            if (!IsOn || paths.Count is 0 or > FileList.MaxItems || _ownShelf.Count >= MaxShelf) return false;
            _ownShelf.Add(new(++_lastNumber, paths));
            foreach (var address in _peers.Keys) OfferShelf(address);
        }
        Changed?.Invoke();
        return true;
    }

    public void Fetch(int number)
    {
        lock (_gate)
        {
            if (_peerShelf.Find(entry => entry.Number == number) is not { IsOpen: true } entry || FetchOf(entry) is not null
                || !MaySend(entry.Address)) return;
            Receive(entry.Address, new(entry.Id, FileOfferKind.Shelf, entry.Count, entry.Name, false));
        }
        Changed?.Invoke();
    }

    public void Unshelve(int number)
    {
        lock (_gate)
        {
            if (_ownShelf.RemoveAll(entry => entry.Number == number) > 0)
            {
                foreach (var outgoing in _exchanges.OfType<OutgoingFiles>().Where(outgoing => outgoing.Shelf?.Number == number).ToList())
                    Cancel(outgoing, FileOfferState.Cancelled);
            }
            else if (_peerShelf.Find(entry => entry.Number == number) is { IsOpen: true } entry) EndShelved(entry, FileOfferState.Cancelled);
        }
        Changed?.Invoke();
    }

    public void Pause(int number, bool paused)
    {
        lock (_gate)
        {
            if (Numbered(number) is not { IsOpen: true } exchange) return;
            exchange.Pause(paused, isHere: true);
            Post(exchange, paused ? FileOfferState.Paused : FileOfferState.Running);
        }
        Changed?.Invoke();
    }

    public void Cancel(int number)
    {
        lock (_gate)
        {
            if (Numbered(number) is not { IsOpen: true } exchange) return;
            Cancel(exchange, FileOfferState.Cancelled);
        }
        Changed?.Invoke();
    }

    public void Remove(int number)
    {
        lock (_gate)
            if (Numbered(number) is { IsOpen: false } exchange) exchange.IsHidden = true;
        Changed?.Invoke();
    }

    public string? FolderOf(int number)
    {
        lock (_gate) return Numbered(number) is IncomingFiles incoming ? incoming.Transfer.Folder : null;
    }

    public void Dispose()
    {
        _port.OpenFiles = null;
        _port.Connected -= Greet;
        _port.DevicesChanged -= ForgetLost;
        _port.Received -= Handle;
        _profiles.Changed -= EndForbidden;
        Task[] running;
        lock (_gate)
        {
            running = _exchanges.OfType<IncomingFiles>().Select(incoming => incoming.Running).ToArray();
            foreach (var exchange in _exchanges.Where(exchange => exchange.IsOpen))
                Post(exchange, exchange switch
                {
                    OutgoingFiles => FileOfferState.Gone,
                    IncomingFiles { IsFromShelf: true } => FileOfferState.Failed,
                    _ => FileOfferState.Cancelled
                });
            EndAll(_ => true);
        }
        Task.WaitAll(running, StopLimit);
        lock (_gate) running = _peers.Values.Select(peer => peer.Sending).ToArray();
        Task.WaitAll(running, StopLimit);
    }

    private static bool Matches(FileExchange exchange, string address, string id) => exchange.Address == address && exchange.Id == id;

    private OutgoingFiles? OutgoingWith(string address, string id) =>
        _exchanges.OfType<OutgoingFiles>().FirstOrDefault(outgoing => Matches(outgoing, address, id));

    private FileExchange? Numbered(int number) => _exchanges.Find(exchange => exchange.Number == number);

    private IEnumerable<T> OpenOf<T>(string address) where T : FileExchange =>
        _exchanges.OfType<T>().Where(exchange => exchange.IsOpen && exchange.Address == address);

    private bool CanSend(string address) =>
        IsOn && _peers.GetValueOrDefault(address) is { IsSharing: true } && MayReceive(address);

    private bool MayReceive(string address) => _profiles.For(address) is { Approved: true, ReceivesFiles: true };

    private bool MaySend(string address) => _profiles.For(address) is { Approved: true, SendsFiles: true };

    private bool MayGetCopies(string address) => _profiles.For(address) is { Approved: true, IsPhone: false, ReceivesClipboard: true };

    private bool MayCopy(string address) => _profiles.For(address) is { Approved: true, IsPhone: false, SendsFiles: true, SendsClipboard: true };

    private bool MayGet(OutgoingFiles outgoing) => MayReceive(outgoing.Address) && (!outgoing.IsCopy || MayGetCopies(outgoing.Address));

    private IEnumerable<OutgoingFiles> OwnCopies =>
        _exchanges.OfType<OutgoingFiles>().Where(outgoing => outgoing is { IsOpen: true, IsCopy: true, IsReplaced: false });

    private IEnumerable<RemoteFiles> CopiesOf(string address) => _copies.Where(files => files.IsOpen && files.Address == address);

    private void Add(FileExchange exchange)
    {
        _exchanges.RemoveAll(saved => saved is OutgoingFiles { IsHidden: true, IsOpen: false });
        _exchanges.Add(exchange);
        if (_exchanges.Count(saved => !saved.IsOpen) > MaxEnded) _exchanges.Remove(_exchanges.Find(saved => !saved.IsOpen)!);
    }

    private void Greet(string address, int version)
    {
        lock (_gate)
        {
            _peers[address] = new();
            foreach (var outgoing in OpenOf<OutgoingFiles>(address)) outgoing.IsConnected = false;
            foreach (var incoming in OpenOf<IncomingFiles>(address)) incoming.IsConfirmed = false;
            foreach (var entry in ShelvedBy(address)) entry.IsConfirmed = false;
            foreach (var files in CopiesOf(address)) files.IsConfirmed = false;
            foreach (var exchange in OpenOf<FileExchange>(address)) exchange.Pause(false, isHere: false);
            if (version >= PcHello.FilesVersion) Post(address, PcMessageType.FilesOn, new[] { IsOn ? (byte)1 : (byte)0 });
        }
    }

    private void ForgetLost()
    {
        lock (_gate)
        {
            var connected = _port.Devices.Select(device => device.Address).ToHashSet();
            foreach (var address in _peers.Keys.Where(address => !connected.Contains(address)).ToList())
            {
                _peers.Remove(address);
                foreach (var outgoing in OpenOf<OutgoingFiles>(address)) outgoing.IsConnected = false;
            }
        }
        Changed?.Invoke();
    }

    private void Handle(string address, PcMessage message)
    {
        switch (message.Type)
        {
            case PcMessageType.FilesOn:
                SetPeerOn(address, message.AsFlag);
                break;
            case PcMessageType.Offer:
                Offered(address, message.AsOffer);
                break;
            case PcMessageType.OfferState:
                StateArrived(address, message.AsOfferState);
                break;
            default:
                return;
        }
        CopyEnded?.Invoke();
        Changed?.Invoke();
    }

    private void SetPeerOn(string address, bool on)
    {
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) is not { } peer) return;
            peer.IsOn = on;
            if (on) StartSharing(address);
            else
            {
                StopSharing(address);
                EndAll(ending => ending == address);
            }
            _port.SetFiles(address, peer.IsSharing);
        }
    }

    private void StartSharing(string address)
    {
        var peer = _peers[address];
        if (!IsOn || !peer.IsOn || peer.IsSharing) return;
        peer.IsSharing = true;
        foreach (var outgoing in OpenOf<OutgoingFiles>(address))
        {
            outgoing.IsConnected = true;
            if (outgoing.IsPrepared) Offer(outgoing);
        }
        foreach (var incoming in OpenOf<IncomingFiles>(address).Where(incoming => incoming.PausedHere)) Post(incoming, FileOfferState.Paused);
        OfferShelf(address);
        if (OpenOf<IncomingFiles>(address).Any() || ShelvedBy(address).Any() || CopiesOf(address).Any()) _ = EndUnconfirmedAsync(address, peer);
    }

    private void StopSharing(string address) => _peers[address].IsSharing = false;

    private void EndAll(Predicate<string> isEnding)
    {
        foreach (var exchange in _exchanges.Where(exchange => exchange.IsOpen && isEnding(exchange.Address)))
        {
            if (exchange is IncomingFiles incoming) incoming.Transfer.Cancel();
            else exchange.TryEnd(FileExchangeState.Cancelled);
            if (exchange is FilePaste paste) paste.Stop();
        }
        foreach (var entry in _peerShelf.Where(entry => isEnding(entry.Address))) entry.IsOpen = false;
        foreach (var files in _copies.Where(files => files.IsOpen && isEnding(files.Address))) files.Close();
    }

    private async Task EndUnconfirmedAsync(string address, Peer peer)
    {
        await Task.Delay(ConfirmLimit).ConfigureAwait(false);
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) != peer) return;
            foreach (var incoming in OpenOf<IncomingFiles>(address).Where(incoming => !incoming.IsConfirmed)) incoming.Transfer.EndAsGone();
            foreach (var entry in ShelvedBy(address).Where(entry => !entry.IsConfirmed)) entry.IsOpen = false;
            foreach (var files in CopiesOf(address).Where(files => !files.IsConfirmed)) End(files, FileExchangeState.Failed);
        }
        CopyEnded?.Invoke();
        Changed?.Invoke();
    }

    private void Offer(OutgoingFiles outgoing)
    {
        Post(outgoing.Address, PcMessageType.Offer, PcJson.Write(outgoing.Offer.ToMessage(outgoing.IsRepeat)));
        outgoing.IsOffered = true;
        if (outgoing.PausedHere) Post(outgoing, FileOfferState.Paused);
        if (outgoing.IsReplaced) Post(outgoing, FileOfferState.Replaced);
    }

    private async Task EndReplacedAsync(OutgoingFiles outgoing)
    {
        while (outgoing is { IsOpen: true } && outgoing.Idle < PasteLimit + ServingInterval) await Task.Delay(PasteCheck).ConfigureAwait(false);
        lock (_gate) Cancel(outgoing, FileOfferState.Gone);
        Changed?.Invoke();
    }

    private async Task PrepareAsync(OutgoingFiles outgoing)
    {
        var listing = await outgoing.Offer.ListAsync().ConfigureAwait(false);
        bool isMissing;
        lock (_gate)
        {
            outgoing.Prepared(listing);
            if (listing.List.Items.Count == 0)
            {
                outgoing.TryEnd(FileExchangeState.Failed);
                outgoing.Shelf?.Declined.Add(outgoing.Address);
            }
            isMissing = outgoing.Shelf is { } && listing.LeftOut > 0;
            if (outgoing.IsOpen && _peers.GetValueOrDefault(outgoing.Address) is { IsSharing: true }) Offer(outgoing);
        }
        if (isMissing) Notice?.Invoke(new(MessageId.OfferIncomplete, NameOf(outgoing.Address)));
        Changed?.Invoke();
    }

    private void Offered(string address, FileOfferMessage offer)
    {
        if (offer.Kind == FileOfferKind.Copy)
        {
            if (CopyOffered(address, offer) is { } files) CopyArrived?.Invoke(files);
            return;
        }
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) is not { IsSharing: true }) return;
            if (offer.Kind == FileOfferKind.Shelf) Shelved(address, offer);
            if (offer.Kind != FileOfferKind.Send) return;
            if (_exchanges.OfType<IncomingFiles>().FirstOrDefault(saved => Matches(saved, address, offer.Id)) is { } known)
            {
                known.IsConfirmed = true;
                Post(known, StateOf(known));
                return;
            }
            if (offer.Again)
            {
                Post(address, offer.Id, FileOfferState.Cancelled);
                return;
            }
            if (!MaySend(address) || OpenOf<IncomingFiles>(address).Count(open => !open.IsFromShelf) >= MaxOpenSends)
            {
                Post(address, offer.Id, FileOfferState.Refused);
                return;
            }

            Post(address, offer.Id, FileOfferState.Accepted);
            Receive(address, offer);
        }
    }

    private void Receive(string address, FileOfferMessage offer)
    {
        var transfer = new FileTransfer(offer.Id, _folder(), cancellationToken => LinkAsync(address, cancellationToken));
        var incoming = new IncomingFiles(++_lastNumber, address, offer, offer.ShownName, transfer);
        transfer.Connected += () => Changed?.Invoke();
        transfer.DiskFilled += () => TellDiskFull(incoming);
        Add(incoming);
        incoming.Running = Task.Run(() => RunAsync(incoming));
    }

    private RemoteFiles? CopyOffered(string address, FileOfferMessage offer)
    {
        lock (_gate)
        {
            if (_peers.GetValueOrDefault(address) is not { IsSharing: true }) return null;
            if (_copies.Find(files => files.Address == address && files.Id == offer.Id) is { } known)
            {
                known.IsConfirmed = true;
                if (!known.IsOpen) Post(address, offer.Id, FileOfferState.Cancelled);
                return null;
            }
            if (CopyArrived is null || offer.Again || !MayCopy(address) || CopiesOf(address).Count() >= MaxCopies) return null;
            foreach (var earlier in CopiesOf(address)) earlier.IsReplaced = true;
            var copy = new RemoteFiles(address, offer, cancellationToken => LinkAsync(address, cancellationToken), BeginPaste);
            copy.Refused += problem => PasteRefused(copy, problem);
            _copies.Add(copy);
            if (_copies.Count(files => !files.IsOpen) > MaxEnded) _copies.Remove(_copies.Find(files => !files.IsOpen)!);
            return copy;
        }
    }

    private FilePaste BeginPaste(RemoteFiles files)
    {
        FilePaste paste;
        lock (_gate)
        {
            if (!files.IsOpen) throw new IOException("The files are no longer offered.");
            paste = new(++_lastNumber, files, EndPaste);
            Add(paste);
        }
        _ = WatchAsync(paste, files);
        Changed?.Invoke();
        return paste;
    }

    private async Task WatchAsync(FilePaste paste, RemoteFiles files)
    {
        while (paste.IsOpen && paste.Idle < (files.IsBusy ? BusyPasteLimit : PasteLimit)) await Task.Delay(PasteCheck).ConfigureAwait(false);
        EndPaste(paste, paste.IsComplete ? FileExchangeState.Done : FileExchangeState.Failed);
    }

    private void EndPaste(FilePaste paste, FileExchangeState state)
    {
        lock (_gate)
        {
            if (!paste.TryEnd(state)) return;
            Post(paste, state == FileExchangeState.Done ? FileOfferState.Done : FileOfferState.Failed);
        }
        Changed?.Invoke();
    }

    private void PasteRefused(RemoteFiles files, FileTransferProblem problem)
    {
        if (problem == FileTransferProblem.InvalidList)
        {
            lock (_gate)
            {
                Post(files.Address, files.Id, FileOfferState.Cancelled);
                End(files, FileExchangeState.Failed);
                if (_links.GetValueOrDefault(files.Address)?.Task is { IsCompletedSuccessfully: true } link) link.Result.Break();
            }
            CopyEnded?.Invoke();
            Changed?.Invoke();
        }
        Notice?.Invoke(new(problem == FileTransferProblem.PathTooLong ? MessageId.PasteTooLong : MessageId.CopyUnreadable, NameOf(files.Address)));
    }

    private void End(RemoteFiles files, FileExchangeState state)
    {
        files.Close();
        foreach (var paste in OpenOf<FilePaste>(files.Address).Where(paste => paste.Id == files.Id))
        {
            paste.TryEnd(state);
            paste.Stop();
        }
    }

    private void Shelved(string address, FileOfferMessage offer)
    {
        if (_peerShelf.Find(entry => entry.Address == address && entry.Id == offer.Id) is { } known)
        {
            known.IsConfirmed = true;
            if (FetchOf(known) is { } fetch) fetch.IsConfirmed = true;
            if (!known.IsOpen) Post(address, offer.Id, FileOfferState.Cancelled);
            return;
        }
        if (ShelvedBy(address).Count() >= MaxShelf) return;
        _peerShelf.Add(new(++_lastNumber, address, offer.Id, offer.ShownName, offer.Count) { WasAllowed = MaySend(address) });
        if (_peerShelf.Count(entry => !entry.IsOpen) > MaxEnded) _peerShelf.Remove(_peerShelf.Find(entry => !entry.IsOpen)!);
    }

    private IEnumerable<PeerShelfEntry> ShelvedBy(string address) => _peerShelf.Where(entry => entry.IsOpen && entry.Address == address);

    private IncomingFiles? FetchOf(PeerShelfEntry entry) =>
        OpenOf<IncomingFiles>(entry.Address).FirstOrDefault(incoming => incoming.Id == entry.Id);

    private void EndShelved(PeerShelfEntry entry, FileOfferState? told)
    {
        entry.IsOpen = false;
        if (told is { } state)
        {
            FetchOf(entry)?.Transfer.Cancel();
            Post(entry.Address, entry.Id, state);
        }
        else FetchOf(entry)?.Transfer.EndAsGone();
    }

    private void OfferShelf(string address)
    {
        if (!CanSend(address)) return;
        var offered = OpenOf<OutgoingFiles>(address).Select(outgoing => outgoing.Shelf).ToHashSet();
        foreach (var entry in _ownShelf.Where(entry => !offered.Contains(entry) && !entry.Declined.Contains(address)))
        {
            var outgoing = new OutgoingFiles(++_lastNumber, new(address, FileOfferKind.Shelf, entry.Paths), entry) { IsHidden = true };
            Add(outgoing);
            _ = PrepareAsync(outgoing);
        }
    }

    private static FileOfferState StateOf(IncomingFiles incoming) => incoming.End switch
    {
        null => FileOfferState.Accepted,
        FileExchangeState.Done => FileOfferState.Done,
        FileExchangeState.Failed => FileOfferState.Failed,
        _ => FileOfferState.Cancelled
    };

    private async Task RunAsync(IncomingFiles incoming)
    {
        var state = await incoming.Transfer.RunAsync().ConfigureAwait(false);
        lock (_gate)
        {
            incoming.TryEnd(state switch
            {
                FileTransferState.Done => FileExchangeState.Done,
                FileTransferState.Cancelled => FileExchangeState.Cancelled,
                _ => FileExchangeState.Failed
            });
            var isBroken = incoming.Transfer.Problem == FileTransferProblem.InvalidList;
            Post(incoming, isBroken ? FileOfferState.Cancelled
                : incoming.IsFromShelf && incoming.End != FileExchangeState.Done ? FileOfferState.Failed : StateOf(incoming));
            if (isBroken && _peerShelf.Find(entry => entry.Address == incoming.Address && entry.Id == incoming.Id) is { } shelved) shelved.IsOpen = false;
            if (isBroken && _links.GetValueOrDefault(incoming.Address)?.Task is { IsCompletedSuccessfully: true } link) link.Result.Break();
        }
        Changed?.Invoke();
        if (state != FileTransferState.Cancelled)
            Notice?.Invoke(new(state == FileTransferState.Done ? MessageId.FilesArrived : MessageId.FilesIncomplete, NameOf(incoming.Address)));
    }

    private void TellDiskFull(IncomingFiles incoming)
    {
        lock (_gate) Post(incoming, FileOfferState.Paused);
        Notice?.Invoke(new(MessageId.FilesDiskFull));
        Changed?.Invoke();
    }

    private void StateArrived(string address, FileStateMessage message)
    {
        var isRefused = false;
        lock (_gate)
        {
            if (message.State is FileOfferState.Cancelled or FileOfferState.Gone
                && ShelvedBy(address).FirstOrDefault(entry => entry.Id == message.Id) is { } entry)
            {
                EndShelved(entry, told: null);
                return;
            }
            if (CopiesOf(address).FirstOrDefault(files => files.Id == message.Id) is { } copy)
            {
                if (message.State == FileOfferState.Replaced) copy.IsReplaced = true;
                else if (message.State is FileOfferState.Cancelled or FileOfferState.Gone) End(copy, FileExchangeState.Failed);
                return;
            }
            var exchange = _exchanges.Find(saved => saved.IsOpen && Matches(saved, address, message.Id));
            if (exchange is null)
            {
                OutgoingWith(address, message.Id)?.ResultArrived(message.State, _peers.GetValueOrDefault(address));
                return;
            }
            if (exchange is OutgoingFiles known) known.IsKnownThere = true;
            if (message.State is FileOfferState.Paused or FileOfferState.Running)
                exchange.Pause(message.State == FileOfferState.Paused, isHere: false);
            else if (exchange is IncomingFiles incoming)
            {
                if (message.State == FileOfferState.Gone) incoming.Transfer.EndAsGone();
                else if (message.State == FileOfferState.Cancelled) incoming.Transfer.Cancel();
            }
            else if (exchange is OutgoingFiles outgoing) isRefused = Answered(outgoing, message.State);
        }
        if (isRefused) Notice?.Invoke(new(MessageId.FilesRefused, NameOf(address)));
    }

    private static bool Answered(OutgoingFiles outgoing, FileOfferState state)
    {
        if (outgoing.Offer.Kind != FileOfferKind.Send)
        {
            if (state != FileOfferState.Cancelled) return false;
            outgoing.Shelf?.Declined.Add(outgoing.Address);
            outgoing.TryEnd(FileExchangeState.Cancelled);
            return false;
        }
        switch (state)
        {
            case FileOfferState.Accepted:
                outgoing.IsAccepted = true;
                return false;
            case FileOfferState.Done:
                outgoing.TryEnd(FileExchangeState.Done);
                return false;
            case FileOfferState.Failed:
                outgoing.TryEnd(FileExchangeState.Failed);
                return false;
            case FileOfferState.Cancelled:
                outgoing.TryEnd(FileExchangeState.Cancelled);
                return false;
            default:
                return state == FileOfferState.Refused && outgoing.TryEnd(FileExchangeState.Refused);
        }
    }

    private void EndCopies(Predicate<RemoteFiles> isEnding)
    {
        foreach (var files in _copies.Where(files => files.IsOpen && isEnding(files)))
        {
            End(files, FileExchangeState.Cancelled);
            Post(files.Address, files.Id, FileOfferState.Cancelled);
        }
    }

    private void EndForbidden()
    {
        lock (_gate)
        {
            foreach (var exchange in _exchanges.Where(exchange => exchange.IsOpen).ToList())
            {
                if (exchange is OutgoingFiles outgoing && !MayGet(outgoing)) Cancel(exchange, FileOfferState.Gone);
                else if (exchange is IncomingFiles { IsFromShelf: false } && !MaySend(exchange.Address)) Cancel(exchange, FileOfferState.Cancelled);
            }
            foreach (var entry in _peerShelf.Where(entry => entry.IsOpen))
            {
                if (MaySend(entry.Address)) entry.WasAllowed = true;
                else if (entry.WasAllowed) EndShelved(entry, FileOfferState.Cancelled);
            }
            EndCopies(files => !MayCopy(files.Address));
            foreach (var address in _peers.Keys) OfferShelf(address);
        }
        CopyEnded?.Invoke();
        Changed?.Invoke();
    }

    private void Cancel(FileExchange exchange, FileOfferState state)
    {
        if (exchange is IncomingFiles incoming) incoming.Transfer.Cancel();
        else if (exchange is FilePaste paste)
        {
            if (paste.TryEnd(FileExchangeState.Cancelled)) Post(paste, FileOfferState.Failed);
            paste.Stop();
        }
        else if (exchange.TryEnd(FileExchangeState.Cancelled))
        {
            Post(exchange, state);
            if (state == FileOfferState.Cancelled && exchange is OutgoingFiles { Offer.Kind: FileOfferKind.Send } outgoing
                && _peers.GetValueOrDefault(exchange.Address) is { IsSharing: true } peer) outgoing.AwaitResult(peer);
        }
    }

    private FileLink Open(string address, Func<PcMessage, Task> send)
    {
        var source = new FileSource(id => FindOffer(address, id)?.Offer);
        var link = new FileLink(send, request => AnswerAsync(address, source, request));
        lock (_gate)
        {
            if (!WaitingFor(address).TrySetResult(link)) _links[address] = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _links[address].TrySetResult(link);
        }
        return link;
    }

    private async Task<PcMessage> AnswerAsync(string address, FileSource source, PcMessage request)
    {
        var id = request.Type == PcMessageType.List ? request.AsList.Id : request.AsRead.Id;
        if (FindOffer(address, id) is { } asked && asked.Idle > ServingInterval)
        {
            asked.Requested();
            Serving?.Invoke();
        }
        try
        {
            var answer = await source.AnswerAsync(request).ConfigureAwait(false);
            if (request.Type == PcMessageType.List && request.AsList.From == 0 && FindOffer(address, id) is { IsCopy: true } copy
                && (await copy.Offer.ListAsync().ConfigureAwait(false)).LeftOut > 0) Notice?.Invoke(new(MessageId.OfferIncomplete, NameOf(address)));
            if (answer.Type == PcMessageType.Bytes) FindOffer(address, id)?.Served(answer.AsBytes.Content.Length);
            if (answer.Type == PcMessageType.ReadFailed && answer.AsReadFailed.Reason == FileReadReason.Gone)
                lock (_gate) OutgoingWith(address, id)?.AnsweredGone();
            return answer;
        }
        catch (InvalidDataException)
        {
            lock (_gate)
                if (FindOffer(address, id) is { } outgoing)
                {
                    outgoing.Shelf?.Declined.Add(address);
                    Cancel(outgoing, FileOfferState.Gone);
                }
            Changed?.Invoke();
            throw;
        }
    }

    private OutgoingFiles? FindOffer(string address, string id)
    {
        lock (_gate)
            return IsOn ? OpenOf<OutgoingFiles>(address).FirstOrDefault(outgoing => outgoing.Id == id && MayGet(outgoing)) : null;
    }

    private Task<FileLink> LinkAsync(string address, CancellationToken cancellationToken)
    {
        lock (_gate) return WaitingFor(address).Task.WaitAsync(cancellationToken);
    }

    private TaskCompletionSource<FileLink> WaitingFor(string address)
    {
        if (_links.GetValueOrDefault(address) is { } waiting
            && !(waiting.Task.IsCompletedSuccessfully && waiting.Task.Result.IsClosed)) return waiting;
        return _links[address] = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private string NameOf(string address) => _profiles.For(address)?.Name ?? "";

    private void Post(FileExchange exchange, FileOfferState state) => Post(exchange.Address, exchange.Id, state);

    private void Post(string address, string id, FileOfferState state)
    {
        if (_peers.GetValueOrDefault(address) is { IsSharing: true }) Post(address, PcMessageType.OfferState, PcJson.Write(new FileStateMessage(id, state)));
    }

    private void Post(string address, PcMessageType type, byte[] content)
    {
        var peer = _peers[address];
        peer.Sending = SendAfterAsync(peer.Sending, address, peer, type, content);
    }

    private async Task SendAfterAsync(Task previous, string address, Peer peer, PcMessageType type, byte[] content)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        lock (_gate)
            if (_peers.GetValueOrDefault(address) != peer) return;
        try
        {
            await _port.SendAsync(address, type, content).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException
            or OperationCanceledException or InvalidOperationException)
        {
            return;
        }
    }

    private sealed class Peer
    {
        public bool IsOn { get; set; }
        public bool IsSharing { get; set; }
        public Task Sending { get; set; } = Task.CompletedTask;
    }
}
