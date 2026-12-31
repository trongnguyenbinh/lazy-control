using System.Net;
using System.Net.Sockets;

namespace LazyControl.Core;

public enum ShareProblem { NoFiles, TooManyFiles, NoText, TextTooLong, NoNetwork, NotOpened, NetworkGone }

public sealed record ShareView(ShareContent? Content = null, string? Link = null, string? Address = null, DateTimeOffset? EndsAt = null,
    int Running = 0, int Finished = 0, bool HasExpired = false, ShareProblem? Problem = null)
{
    public IReadOnlyList<ShareNetwork> Networks { get; init; } = [];
    public int Number { get; init; }

    public override string ToString() => nameof(ShareView);
}

public sealed class QuickShare(Func<Texts> texts, Func<IReadOnlyList<ShareNetwork>> networks, TimeProvider clock, ShareLimits? limits = null) : IDisposable
{
    public const int MaxFiles = 200;
    public const int MaxText = 100_000;
    private static readonly TimeSpan Life = TimeSpan.FromMinutes(10);
    private readonly object _change = new();
    private Current? _current;
    private int _lastNumber;
    private bool _hasExpired;
    private ShareProblem? _problem;
    private bool _isDisposed;

    public event Action? Changed;
    public event Action? Serving;

    public ShareView View
    {
        get
        {
            lock (_change)
            {
                if (_current is not { } current) return new(HasExpired: _hasExpired, Problem: _problem) { Number = _lastNumber };
                var (running, finished) = current.Server.Downloads;
                var isClosed = current.Server.IsClosed;
                return new(current.Link.Content, isClosed ? null : $"http://{current.Here}/{current.Link.Secret}", current.Here.Address.ToString(),
                    current.Server.EndsAt, running, finished, isClosed, _problem) { Networks = current.Networks, Number = _lastNumber };
            }
        }
    }

    public void ShareFiles(IReadOnlyList<string> paths)
    {
        if (paths.Count > MaxFiles)
        {
            Refuse(ShareProblem.TooManyFiles);
            return;
        }
        var content = ShareContent.OfFiles(paths);
        if (content.Files.Count == 0) Refuse(ShareProblem.NoFiles);
        else Start(content);
    }

    public void ShareText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) Refuse(ShareProblem.NoText);
        else if (text.Length > MaxText) Refuse(ShareProblem.TextTooLong);
        else Start(ShareContent.OfText(text));
    }

    public void Choose(string address)
    {
        lock (_change)
        {
            if (_current is not { } current || current.Here.Address.ToString() == address || current.Networks.All(network => network.Address != address)) return;
            _problem = null;
            if (Open(current.Server, address) is { } here) _current = current with { Here = here };
            else _problem = ShareProblem.NotOpened;
        }
        Changed?.Invoke();
    }

    public void RefreshNetworks()
    {
        lock (_change)
        {
            if (_current is not { Server.IsClosed: false } current) return;
            var choices = networks();
            if (choices.Any(network => network.Address == current.Here.Address.ToString())) _current = current with { Networks = choices };
            else
            {
                End(hasExpired: false);
                _problem = ShareProblem.NetworkGone;
            }
        }
        Changed?.Invoke();
    }

    public void Stop()
    {
        lock (_change) End(hasExpired: false);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        lock (_change)
        {
            _isDisposed = true;
            End(hasExpired: false);
        }
    }

    private void Start(ShareContent content)
    {
        lock (_change)
        {
            if (_isDisposed) return;
            End(hasExpired: false);
            var choices = networks();
            if (choices.Count == 0) _problem = ShareProblem.NoNetwork;
            else Start(content, choices);
        }
        Changed?.Invoke();
    }

    private void Start(ShareContent content, IReadOnlyList<ShareNetwork> choices)
    {
        var link = new ShareLink(content);
        var server = new ShareServer(link, texts, clock, Life, limits ?? new());
        foreach (var choice in choices)
        {
            if (Open(server, choice.Address) is not { } here) continue;
            _current = new(link, server, choices, here);
            _lastNumber++;
            server.Changed += OnServerChanged;
            server.Serving += OnServing;
            return;
        }
        server.Dispose();
        _problem = ShareProblem.NotOpened;
    }

    private static IPEndPoint? Open(ShareServer server, string address)
    {
        try
        {
            return server.Listen(IPAddress.Parse(address));
        }
        catch (Exception error) when (error is SocketException or ObjectDisposedException)
        {
            return null;
        }
    }

    private void Refuse(ShareProblem problem)
    {
        lock (_change)
        {
            if (_isDisposed) return;
            _problem = problem;
        }
        Changed?.Invoke();
    }

    private void End(bool hasExpired)
    {
        var ended = _current;
        _current = null;
        _hasExpired = hasExpired;
        _problem = null;
        if (ended is null) return;
        ended.Server.Changed -= OnServerChanged;
        ended.Server.Serving -= OnServing;
        ended.Server.Dispose();
    }

    private void OnServerChanged()
    {
        lock (_change)
            if (_current is { Server: { IsClosed: true, Downloads.Running: 0 } }) End(hasExpired: true);
        Changed?.Invoke();
    }

    private void OnServing() => Serving?.Invoke();

    private sealed record Current(ShareLink Link, ShareServer Server, IReadOnlyList<ShareNetwork> Networks, IPEndPoint Here)
    {
        public override string ToString() => nameof(Current);
    }
}
