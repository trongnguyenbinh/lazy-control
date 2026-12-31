namespace LazyControl.Core;

public sealed class PictureExchange : IDisposable
{
    private const int MaxOffered = 128;
    private const int MaxAnswersPerSecond = 20;
    private readonly IPcPort _port;
    private readonly PcPeers _peers;
    private readonly TimeProvider _clock;
    private readonly Func<byte[], byte[]?> _decode;
    private readonly object _gate = new();
    private readonly Dictionary<string, Peer> _open = [];
    private readonly Dictionary<string, PictureStore> _stores = [];
    private readonly LinkedList<(string Name, byte[] Png)> _offered = [];
    private readonly ITimer _timer;

    public PictureExchange(IPcPort port, DeviceProfileStore profiles, TimeProvider clock, Func<byte[], byte[]?> decode)
    {
        _port = port;
        _clock = clock;
        _decode = decode;
        _peers = new(port, profiles);
        _peers.Began += Begin;
        _peers.Ended += End;
        port.Received += Receive;
        _timer = clock.CreateTimer(_ => AskAll(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public Func<string, string, bool> HasNamed { get; set; } = (_, _) => false;

    public IReadOnlyList<string> Holders
    {
        get
        {
            lock (_gate) return [.. _stores.Keys];
        }
    }

    public event Action? Changed;

    public string? Offer(byte[]? png)
    {
        if (png is null || SmallPicture.NameOf(png) is not { } name) return null;
        lock (_gate)
        {
            for (var node = _offered.First; node is not null; node = node.Next)
            {
                if (node.Value.Name != name) continue;
                _offered.Remove(node);
                break;
            }
            _offered.AddLast((name, png));
            if (_offered.Count > MaxOffered) _offered.RemoveFirst();
        }
        return name;
    }

    public void Want(string address, string? name)
    {
        if (name is null) return;
        lock (_gate)
        {
            if (!_open.ContainsKey(address)) return;
            if (!_stores.TryGetValue(address, out var store)) _stores[address] = store = new(_clock);
            store.Want(name);
        }
        Ask(address);
    }

    public byte[]? Find(string address, string? name)
    {
        lock (_gate) return name is null ? null : _stores.GetValueOrDefault(address)?.Find(name);
    }

    public void Forget(string address)
    {
        lock (_gate) _stores.Remove(address);
    }

    public void Dispose()
    {
        _port.Received -= Receive;
        _peers.Dispose();
        _timer.Dispose();
    }

    private void Begin(string address, PcOutbox outbox)
    {
        lock (_gate) _open[address] = new(outbox, new(MaxAnswersPerSecond, TimeSpan.FromSeconds(1), _clock));
    }

    private void End(string address)
    {
        lock (_gate)
        {
            _open.Remove(address);
            _stores.GetValueOrDefault(address)?.EndSession();
        }
    }

    private void Receive(string address, PcMessage message)
    {
        if (message.Type == PcMessageType.ImageAsk) Answer(address, message.AsImageAsk);
        else if (message.Type == PcMessageType.Image) Take(address, message.AsImage);
    }

    private void Answer(string address, string name)
    {
        if (!HasNamed(address, name)) return;
        lock (_gate)
        {
            var png = _offered.FirstOrDefault(offered => offered.Name == name).Png;
            if (png is null || _open.GetValueOrDefault(address) is not { } peer || !peer.Answers.TryCount()) return;
            _ = peer.Outbox.Post(PcMessageType.Image, SmallPicture.Pack(name, png));
        }
    }

    private void Take(string address, (string Name, byte[] Png) picture)
    {
        lock (_gate)
            if (_stores.GetValueOrDefault(address)?.TakeAnswer(picture.Name) is not true) return;
        var decoded = _decode(picture.Png);
        lock (_gate)
            if (decoded is not null) _stores.GetValueOrDefault(address)?.Hold(picture.Name, decoded);
        Ask(address);
        if (decoded is not null) Changed?.Invoke();
    }

    private void AskAll()
    {
        List<string> addresses;
        lock (_gate) addresses = [.. _open.Keys];
        foreach (var address in addresses) Ask(address);
    }

    private void Ask(string address)
    {
        lock (_gate)
        {
            if (_open.GetValueOrDefault(address) is not { } peer || _stores.GetValueOrDefault(address) is not { } store) return;
            var questions = store.TakeQuestions();
            foreach (var name in questions) _ = peer.Outbox.Post(PcMessageType.ImageAsk, SmallPicture.BytesOf(name));
            if (questions.Count > 0) _timer.Change(PictureStore.AnswerLimit, Timeout.InfiniteTimeSpan);
        }
    }

    private sealed record Peer(PcOutbox Outbox, RateLimit Answers);
}
