using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace LazyControl.Core;

public enum PairingResult { Paired, Cancelled, Busy, Failed }

public sealed record PcNetworkOptions
{
    public IPAddress Bind { get; init; } = IPAddress.Any;
    public int Port { get; init; } = PcDiscovery.Port;
    public bool Discover { get; init; } = true;
    public int SecondDialMs { get; init; } = 3000;
    public int RetryMs { get; init; } = 5000;
    public int FilesRetryMs { get; init; } = 5000;
    public int ScreenRetryMs { get; init; } = 5000;
    public int ScreenIdleMs { get; init; } = 5000;
    public int ScreenSteadyMs { get; init; } = 10_000;
    public int ContentRetryMs { get; init; } = 5000;
    public int ContentGapMs { get; init; } = 1000;
    public int ContentSteadyMs { get; init; } = 10_000;
}

public sealed class PcNetwork : IScreenPort, IContentPort, IDisposable
{
    private const int DialTickMs = 500;
    private const int TokenSize = 16;
    private const int MaxPending = 16;
    private const int MaxScreenFailures = 3;
    private const int MaxContentFailures = 3;
    private static readonly TimeSpan ScreenWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ContentWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan HelloTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PairingTimeout = TimeSpan.FromSeconds(60);
    private readonly PcIdentity _identity;
    private readonly string _name;
    private readonly DeviceProfileStore _profiles;
    private readonly PcNetworkOptions _options;
    private readonly TcpListener _listener;
    private readonly PcDiscovery? _discovery;
    private readonly PairingGate _pairing = new(() => Environment.TickCount64);
    private readonly SemaphoreSlim _pending = new(MaxPending, MaxPending);
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly Dictionary<string, PcSession> _sessions = [];
    private readonly Dictionary<string, long> _nextDial = [];
    private readonly HashSet<string> _dialing = [];
    private readonly HashSet<string> _unreachable = [];
    private readonly HashSet<string> _mismatched = [];
    private StartedPairing? _started;
    private CancellationTokenSource? _accepted;

    public PcNetwork(PcIdentity identity, string name, DeviceProfileStore profiles, PcNetworkOptions? options = null)
    {
        _identity = identity;
        _name = RemoteDevice.FromReportedName(identity.Id, name).Name;
        _profiles = profiles;
        _options = options ?? new();
        _listener = Listen(_options);
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        try
        {
            if (_options.Discover) _discovery = new(identity.Id, _name, Port);
        }
        catch (SocketException)
        {
            _discovery = null;
        }
        if (_discovery is not null) _discovery.Changed += RaiseNearby;
        _profiles.Changed += CloseRevoked;
    }

    public int Port { get; }
    public string Id => _identity.Id;
    public OpenFileLink? OpenFiles { get; set; }
    public ConfirmPairing Confirm { get; set; } = (_, _, _) => Task.FromResult(false);

    public bool PairingOpen
    {
        get => _pairing.IsOpen;
        set => _pairing.IsOpen = value;
    }

    public IReadOnlyList<NearbyPc> Nearby => _discovery?.Nearby.All ?? [];

    public IReadOnlyList<RemoteDevice> Devices
    {
        get
        {
            lock (_gate)
                return _sessions.Values.Where(session => session.IsRunning).Select(session => session.Device)
                    .OrderBy(device => device.Address, StringComparer.Ordinal).ToList();
        }
    }

    public event Action? DevicesChanged;
    public event Action<string, int>? Connected;
    public event Action? NearbyChanged;
    public event Action<string, PcMessage>? Received;
    public event Action<string, bool>? ScreenChanged;
    public event Action<string>? ScreenFailed;
    public event Action<string, int, bool>? ContentChanged;
    public event Action<StatusMessage>? Notice;
    public event Action<PairingResult, string>? PairingEnded;

    public void Start()
    {
        _ = AcceptLoopAsync();
        _ = DialLoopAsync();
        _discovery?.Start();
    }

    public bool IsUnreachable(string address)
    {
        lock (_gate) return _unreachable.Contains(address);
    }

    public Task SendAsync(string address, PcMessageType type, ReadOnlyMemory<byte> content = default) =>
        Find(address) is { } session
            ? session.SendAsync(type, content)
            : Task.FromException(new IOException("The other device is not connected."));

    public void SetControl(string address, bool active) => Find(address)?.SetControl(active);

    public void SetFiles(string address, bool on) => Find(address)?.SetFiles(on);

    public IDisposable? HoldScreen(string address) => Find(address)?.Screen.Hold();

    public async Task<PairingResult> PairAsync(string host, int port, string? expectedId, CancellationToken cancellationToken)
    {
        if (!_pairing.TryStart()) return PairingResult.Busy;
        using var started = new StartedPairing(_stop.Token, cancellationToken) { PeerId = expectedId };
        lock (_gate) _started = started;
        try
        {
            started.CancelAfter(PairingTimeout + HelloTimeout);
            using var channel = await PcChannel.ConnectAsync(host, port, _identity, started.Token).ConfigureAwait(false);
            if (expectedId is not null && channel.PeerId != expectedId) return PairingResult.Failed;
            started.PeerId = channel.PeerId;
            await channel.SendHelloAsync(Hello(PcPurpose.Pair, ""), started.Token).ConfigureAwait(false);
            var hello = await ReceiveReplyAsync(channel, PcPurpose.Pair, "", started.Token).ConfigureAwait(false);
            var isPaired = await new Pairing(channel, Id, NameOf(channel, hello), Confirm).RunAsync(started.Token).ConfigureAwait(false);
            if (!isPaired || cancellationToken.IsCancellationRequested) return PairingResult.Cancelled;
            return Remember(channel, hello, $"{host}:{port}") ? PairingResult.Paired : PairingResult.Failed;
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            return cancellationToken.IsCancellationRequested || started.IsCrossed ? PairingResult.Cancelled : PairingResult.Failed;
        }
        finally
        {
            lock (_gate) _started = null;
            _pairing.End();
            started.Finish();
        }
    }

    public void CancelAcceptedPairing()
    {
        lock (_gate) _ = _accepted?.CancelAsync();
    }

    public static bool TryParseHost(string text, out string host, out int port)
    {
        host = text.Trim();
        port = PcDiscovery.Port;
        var colon = host.LastIndexOf(':');
        if (colon > 0 && host.IndexOf(':') == colon)
        {
            if (!int.TryParse(host.AsSpan(colon + 1), out port) || port is <= 0 or > ushort.MaxValue) return false;
            host = host[..colon];
        }
        return Uri.CheckHostName(host) != UriHostNameType.Unknown;
    }

    public void Dispose()
    {
        _profiles.Changed -= CloseRevoked;
        _stop.Cancel();
        _listener.Dispose();
        _discovery?.Dispose();
        List<PcSession> sessions;
        lock (_gate)
        {
            sessions = [.. _sessions.Values];
            _sessions.Clear();
        }
        foreach (var session in sessions) session.Dispose();
    }

    private static TcpListener Listen(PcNetworkOptions options)
    {
        var listener = new TcpListener(options.Bind, options.Port);
        listener.Server.ExclusiveAddressUse = true;
        try
        {
            listener.Start();
            return listener;
        }
        catch (SocketException) when (options.Port != 0)
        {
            listener.Dispose();
            return Listen(options with { Port = 0 });
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                if (_pending.Wait(0)) _ = AcceptAsync(client);
                else client.Dispose();
            }
            catch (SocketException)
            {
                await Task.Delay(DialTickMs, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private async Task AcceptAsync(TcpClient client)
    {
        PcChannel? channel = null;
        var isKept = false;
        try
        {
            PcHello hello;
            try
            {
                using var timeout = Timeout(HelloTimeout);
                channel = await PcChannel.AcceptAsync(client, _identity, timeout.Token).ConfigureAwait(false);
                hello = await channel.ReceiveHelloAsync(timeout.Token).ConfigureAwait(false);
            }
            finally
            {
                _pending.Release();
            }
            if (hello.Purpose == PcPurpose.Pair) await AcceptPairingAsync(channel, hello).ConfigureAwait(false);
            else if (hello.Purpose == PcPurpose.Session) isKept = await AcceptSessionAsync(channel, hello).ConfigureAwait(false);
            else if (hello.Purpose == PcPurpose.Data) isKept = await AcceptDataAsync(channel, hello).ConfigureAwait(false);
            else if (hello.Purpose == PcPurpose.Screen) await AcceptScreenAsync(channel, hello).ConfigureAwait(false);
            else if (hello.Purpose == PcPurpose.Content) await AcceptContentAsync(channel, hello).ConfigureAwait(false);
            else if (hello.Purpose == PcPurpose.Files) await AcceptFilesAsync(channel, hello).ConfigureAwait(false);
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            return;
        }
        finally
        {
            if (!isKept)
            {
                channel?.Dispose();
                client.Dispose();
            }
        }
    }

    private async Task AcceptPairingAsync(PcChannel channel, PcHello hello)
    {
        await GiveWayAsync(channel.PeerId).ConfigureAwait(false);
        if (!_pairing.TryAccept()) return;
        var name = NameOf(channel, hello);
        var pairing = new Pairing(channel, Id, name, Confirm);
        var isPaired = false;
        var result = PairingResult.Failed;
        using var timeout = Timeout(PairingTimeout);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        lock (_gate) _accepted = cancelled;
        try
        {
            await channel.SendHelloAsync(Hello(PcPurpose.Pair, ""), cancelled.Token).ConfigureAwait(false);
            isPaired = await pairing.RunAsync(cancelled.Token).ConfigureAwait(false) && !cancelled.IsCancellationRequested;
            if (!isPaired) result = PairingResult.Cancelled;
            else if (Remember(channel, hello, channel.RemoteAddress.ToString())) result = PairingResult.Paired;
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            if (cancelled.IsCancellationRequested && !timeout.IsCancellationRequested) result = PairingResult.Cancelled;
        }
        finally
        {
            lock (_gate) _accepted = null;
            if (pairing.Started) _pairing.Count(isPaired);
            _pairing.End();
            if (pairing.Started) PairingEnded?.Invoke(result, name);
        }
    }

    private async Task GiveWayAsync(string peerId)
    {
        StartedPairing? own;
        lock (_gate) own = _started;
        if (own?.PeerId == peerId && !IsLowerThan(peerId)) await own.CrossAsync().ConfigureAwait(false);
    }

    private async Task<bool> AcceptSessionAsync(PcChannel channel, PcHello hello)
    {
        var address = DeviceProfile.PcAddress(channel.PeerId);
        if (!IsPaired(address)) return false;
        var session = new PcSession(new(address, NameOf(channel, hello)), hello.Kind, hello.Session, isOwn: false, channel, Dispatch,
            _options.ScreenIdleMs, _options.ScreenSteadyMs, _options.ContentSteadyMs);
        if (!TryKeep(session)) return false;
        try
        {
            using var timeout = Timeout(HelloTimeout);
            await channel.SendHelloAsync(Hello(PcPurpose.Session, hello.Session), timeout.Token).ConfigureAwait(false);
        }
        catch
        {
            Close(session);
            throw;
        }
        Run(session, hello);
        return true;
    }

    private async Task<bool> AcceptDataAsync(PcChannel channel, PcHello hello)
    {
        if (Find(DeviceProfile.PcAddress(channel.PeerId)) is not { IsOwn: false } session || session.Token != hello.Session
            || session.HasData) return false;
        using var timeout = Timeout(HelloTimeout);
        await channel.SendHelloAsync(Hello(PcPurpose.Data, hello.Session), timeout.Token).ConfigureAwait(false);
        return session.TryAttach(channel);
    }

    private async Task AcceptFilesAsync(PcChannel channel, PcHello hello)
    {
        if (Find(DeviceProfile.PcAddress(channel.PeerId)) is not { IsOwn: false } session || session.Token != hello.Session) return;
        using (var timeout = Timeout(HelloTimeout))
        {
            await session.FilesOnAsync().WaitAsync(timeout.Token).ConfigureAwait(false);
            await channel.SendHelloAsync(Hello(PcPurpose.Files, hello.Session), timeout.Token).ConfigureAwait(false);
        }
        await RunFilesAsync(session, channel).ConfigureAwait(false);
    }

    private async Task KeepFilesAsync(PcSession session, NearbyPc target)
    {
        while (!session.Ended.IsCancellationRequested)
        {
            try
            {
                await session.FilesOnAsync().WaitAsync(session.Ended).ConfigureAwait(false);
                await DialFilesAsync(session, target).ConfigureAwait(false);
            }
            catch (Exception error) when (IsConnectionError(error))
            {
                if (session.Ended.IsCancellationRequested) return;
            }
            await Task.Delay(_options.FilesRetryMs, session.Ended).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task DialFilesAsync(PcSession session, NearbyPc target)
    {
        using var timeout = Timeout(HelloTimeout);
        using var channel = await PcChannel.ConnectAsync(target.Host, target.Port, _identity, timeout.Token).ConfigureAwait(false);
        if (DeviceProfile.PcAddress(channel.PeerId) != session.Device.Address) return;
        await channel.SendHelloAsync(Hello(PcPurpose.Files, session.Token), timeout.Token).ConfigureAwait(false);
        await ReceiveReplyAsync(channel, PcPurpose.Files, session.Token, timeout.Token).ConfigureAwait(false);
        await RunFilesAsync(session, channel).ConfigureAwait(false);
    }

    private Task RunFilesAsync(PcSession session, PcChannel channel) =>
        OpenFiles is { } open ? session.RunFilesAsync(channel, send => open(session.Device.Address, send)) : Task.CompletedTask;

    private async Task AcceptScreenAsync(PcChannel channel, PcHello hello)
    {
        if (Find(DeviceProfile.PcAddress(channel.PeerId)) is not { IsOwn: false } session || session.Token != hello.Session) return;
        using (var timeout = Timeout(ScreenWait))
        {
            await session.Screen.WantedAsync().WaitAsync(timeout.Token).ConfigureAwait(false);
            await channel.SendHelloAsync(Hello(PcPurpose.Screen, hello.Session), timeout.Token).ConfigureAwait(false);
        }
        await RunScreenAsync(session, channel).ConfigureAwait(false);
    }

    private async Task KeepScreenAsync(PcSession session, NearbyPc target)
    {
        var failures = 0;
        while (!session.Ended.IsCancellationRequested)
        {
            if (!session.Screen.IsWanted) failures = 0;
            var end = LineEnd.BrokenEarly;
            try
            {
                await session.Screen.WantedAsync().WaitAsync(session.Ended).ConfigureAwait(false);
                end = await DialScreenAsync(session, target).ConfigureAwait(false);
            }
            catch (Exception error) when (IsConnectionError(error))
            {
                if (session.Ended.IsCancellationRequested) return;
            }
            if (end == LineEnd.NoFault || !session.Screen.IsWanted)
            {
                failures = 0;
                continue;
            }
            failures = end == LineEnd.BrokenEarly ? failures + 1 : 0;
            if (failures == MaxScreenFailures)
            {
                failures = 0;
                Tell(() => ScreenFailed?.Invoke(session.Device.Address));
            }
            await Task.Delay(_options.ScreenRetryMs, session.Ended).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task<LineEnd> DialScreenAsync(PcSession session, NearbyPc target)
    {
        using var timeout = Timeout(HelloTimeout);
        using var channel = await PcChannel.ConnectAsync(target.Host, target.Port, _identity, timeout.Token).ConfigureAwait(false);
        if (DeviceProfile.PcAddress(channel.PeerId) != session.Device.Address) return LineEnd.BrokenEarly;
        await channel.SendHelloAsync(Hello(PcPurpose.Screen, session.Token), timeout.Token).ConfigureAwait(false);
        await ReceiveReplyAsync(channel, PcPurpose.Screen, session.Token, timeout.Token).ConfigureAwait(false);
        return await RunScreenAsync(session, channel).ConfigureAwait(false);
    }

    private Task<LineEnd> RunScreenAsync(PcSession session, PcChannel channel)
    {
        var address = session.Device.Address;
        return session.Screen.RunAsync(channel, isOpen =>
        {
            if (Find(address) == session) Tell(() => ScreenChanged?.Invoke(address, isOpen));
        }, message => Dispatch(address, message));
    }

    private async Task AcceptContentAsync(PcChannel channel, PcHello hello)
    {
        if (Find(DeviceProfile.PcAddress(channel.PeerId)) is not { IsOwn: false, Kind: DeviceKind.Phone } session || session.Token != hello.Session) return;
        ContentTerm? term;
        using (var timeout = Timeout(ContentWait))
        {
            term = await session.Content.TermOfAsync(hello.Look!.Value, timeout.Token).ConfigureAwait(false);
            if (term is null) return;
            await channel.SendHelloAsync(Hello(PcPurpose.Content, hello.Session, term.Look), timeout.Token).ConfigureAwait(false);
        }
        await RunContentAsync(session, channel, term).ConfigureAwait(false);
    }

    private async Task KeepContentAsync(PcSession session, NearbyPc target)
    {
        var (look, failures, nextDial, nextLook) = (0, 0, 0L, 0L);
        try
        {
            while (true)
            {
                var term = await session.Content.TermAsync().WaitAsync(session.Ended).ConfigureAwait(false);
                if (term.Look != look) (look, failures, nextDial) = (term.Look, 0, nextLook);
                var wait = failures == MaxContentFailures ? System.Threading.Timeout.Infinite : (int)Math.Max(0, nextDial - Environment.TickCount64);
                await Task.Delay(wait, term.Ended).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                if (term.Ended.IsCancellationRequested) continue;
                var now = Environment.TickCount64;
                (nextDial, nextLook) = (now + _options.ContentRetryMs, now + _options.ContentGapMs);
                failures = await TryContentAsync(session, target, term).ConfigureAwait(false) switch
                {
                    LineEnd.BrokenLate => 0,
                    LineEnd.BrokenEarly => failures + 1,
                    _ => failures
                };
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }

    private async Task<LineEnd> TryContentAsync(PcSession session, NearbyPc target, ContentTerm term)
    {
        try
        {
            using var timeout = Timeout(HelloTimeout);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, term.Ended);
            using var channel = await PcChannel.ConnectAsync(target.Host, target.Port, _identity, limit.Token).ConfigureAwait(false);
            if (DeviceProfile.PcAddress(channel.PeerId) != session.Device.Address) return LineEnd.BrokenEarly;
            await channel.SendHelloAsync(Hello(PcPurpose.Content, session.Token, term.Look), limit.Token).ConfigureAwait(false);
            await ReceiveReplyAsync(channel, PcPurpose.Content, session.Token, limit.Token, term.Look).ConfigureAwait(false);
            return await RunContentAsync(session, channel, term).ConfigureAwait(false);
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            return term.Ended.IsCancellationRequested ? LineEnd.NoFault : LineEnd.BrokenEarly;
        }
    }

    private Task<LineEnd> RunContentAsync(PcSession session, PcChannel channel, ContentTerm term)
    {
        var address = session.Device.Address;
        return session.Content.RunAsync(channel, term, isOpen =>
        {
            if (Find(address) == session) Tell(() => ContentChanged?.Invoke(address, term.Look, isOpen));
        }, message => Dispatch(address, message));
    }

    private void Tell(Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception error)
        {
            Notice?.Invoke(new(MessageId.LinkFailed, error.GetType().Name));
        }
    }

    private async Task DialLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            foreach (var profile in _profiles.All().Where(profile => profile is { IsPc: true, Approved: true }))
                if (TargetOf(profile) is { } target && ShouldDial(profile.Address))
                    _ = DialAsync(profile, target);
            await Task.Delay(DialTickMs, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private NearbyPc? TargetOf(DeviceProfile profile)
    {
        if (_discovery?.Nearby.For(profile.PcId) is { } nearby) return nearby;
        return profile.Host is { } saved && TryParseHost(saved, out var host, out var port)
            ? new(profile.PcId, profile.Name, host, port)
            : null;
    }

    private bool ShouldDial(string address)
    {
        lock (_gate)
        {
            var now = Environment.TickCount64;
            if (_sessions.ContainsKey(address))
            {
                _nextDial.Remove(address);
                return false;
            }
            if (!_nextDial.TryGetValue(address, out var next))
                _nextDial[address] = next = now + (IsLowerThan(DeviceProfile.PcIdOf(address)) ? 0 : _options.SecondDialMs);
            if (now < next || !_dialing.Add(address)) return false;
            _nextDial[address] = now + _options.RetryMs;
            return true;
        }
    }

    private async Task DialAsync(DeviceProfile profile, NearbyPc target)
    {
        PcChannel? control = null;
        PcChannel? data = null;
        PcSession? session = null;
        var isKept = false;
        try
        {
            using var timeout = Timeout(HelloTimeout);
            control = await PcChannel.ConnectAsync(target.Host, target.Port, _identity, timeout.Token).ConfigureAwait(false);
            if (control.PeerId != profile.PcId)
            {
                bool isNew;
                lock (_gate) isNew = _mismatched.Add(profile.Address);
                if (isNew) Notice?.Invoke(new(MessageId.PcMismatch, profile.Name));
                return;
            }

            var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TokenSize));
            await control.SendHelloAsync(Hello(PcPurpose.Session, token), timeout.Token).ConfigureAwait(false);
            var hello = await ReceiveReplyAsync(control, PcPurpose.Session, token, timeout.Token).ConfigureAwait(false);
            session = new(new(profile.Address, NameOf(control, hello)), hello.Kind, token, isOwn: true, control, Dispatch,
                _options.ScreenIdleMs, _options.ScreenSteadyMs, _options.ContentSteadyMs);
            if (!TryKeep(session)) return;

            data = await PcChannel.ConnectAsync(target.Host, target.Port, _identity, timeout.Token).ConfigureAwait(false);
            if (data.PeerId != profile.PcId) return;
            await data.SendHelloAsync(Hello(PcPurpose.Data, token), timeout.Token).ConfigureAwait(false);
            await ReceiveReplyAsync(data, PcPurpose.Data, token, timeout.Token).ConfigureAwait(false);
            isKept = session.TryAttach(data);
            if (!isKept) return;
            Run(session, hello);
            if (hello.Version >= PcHello.FilesVersion) _ = KeepFilesAsync(session, target);
            if (hello.Version >= PcHello.ScreenVersion && hello.Kind != DeviceKind.Phone) _ = KeepScreenAsync(session, target);
            if (hello.Version >= PcHello.ContentVersion && hello.Kind == DeviceKind.Phone) _ = KeepContentAsync(session, target);
            SaveHost(profile.Address, $"{target.Host}:{target.Port}");
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            if (error is SocketException or OperationCanceledException && control is null) SetUnreachable(profile.Address);
        }
        finally
        {
            if (!isKept)
            {
                if (session is not null) Close(session);
                data?.Dispose();
                control?.Dispose();
            }
            lock (_gate) _dialing.Remove(profile.Address);
        }
    }

    private bool TryKeep(PcSession session)
    {
        PcSession? old;
        lock (_gate)
        {
            if (_stop.IsCancellationRequested || !IsPaired(session.Device.Address)) return false;
            if (_sessions.TryGetValue(session.Device.Address, out old) && IsOpenedByLower(old) && !IsOpenedByLower(session)) return false;
            _sessions[session.Device.Address] = session;
        }
        if (old is null) return true;
        old.Dispose();
        DevicesChanged?.Invoke();
        return true;
    }

    private void Run(PcSession session, PcHello hello)
    {
        SaveKind(session);
        lock (_gate)
        {
            _unreachable.Remove(session.Device.Address);
            _mismatched.Remove(session.Device.Address);
            if (_sessions.GetValueOrDefault(session.Device.Address) != session) return;
            session.IsRunning = true;
        }
        Connected?.Invoke(session.Device.Address, hello.Version);
        _ = Task.Run(() => CloseAfterAsync(session));
        if (hello.Version != PcHello.CurrentVersion)
            Notice?.Invoke(new(MessageId.PcUpdate, hello.Version < PcHello.CurrentVersion ? session.Device.Name : _name));
        DevicesChanged?.Invoke();
    }

    private async Task CloseAfterAsync(PcSession session)
    {
        await session.RunAsync().ConfigureAwait(false);
        Close(session);
    }

    private void Close(PcSession session)
    {
        bool isCurrent;
        lock (_gate)
        {
            isCurrent = _sessions.GetValueOrDefault(session.Device.Address) == session;
            if (isCurrent) _sessions.Remove(session.Device.Address);
        }
        session.Dispose();
        if (isCurrent) DevicesChanged?.Invoke();
    }

    private void CloseRevoked()
    {
        List<PcSession> revoked;
        lock (_gate) revoked = _sessions.Values.Where(session => !IsPaired(session.Device.Address)).ToList();
        foreach (var session in revoked) Close(session);
    }

    private void Dispatch(string address, PcMessage message)
    {
        if (message.Type == PcMessageType.Enter && Find(address) is { Kind: DeviceKind.Phone } && _profiles.For(address) is not { IsPhone: true })
        {
            _ = SendAsync(address, PcMessageType.EnterReply, new byte[] { 0 }).ContinueWith(sent => sent.Exception, TaskScheduler.Default);
            return;
        }
        try
        {
            Received?.Invoke(address, message);
        }
        catch (Exception error) when (error is not InvalidDataException)
        {
            Notice?.Invoke(new(MessageId.LinkFailed, error.GetType().Name));
            throw;
        }
    }

    private void RaiseNearby() => NearbyChanged?.Invoke();

    private void SetUnreachable(string address)
    {
        lock (_gate)
            if (!_unreachable.Add(address)) return;
        DevicesChanged?.Invoke();
    }

    private bool Remember(PcChannel channel, PcHello hello, string host)
    {
        var address = DeviceProfile.PcAddress(channel.PeerId);
        var name = NameOf(channel, hello);
        lock (_gate) _nextDial.Remove(address);
        return TryUpdate(address, saved => (saved ?? new(address, name)).PairedAt(name, host) with { Kind = hello.Kind });
    }

    private void SaveKind(PcSession session) =>
        TryUpdate(session.Device.Address, saved => saved is { Approved: true } && saved.Kind != session.Kind && Find(saved.Address) == session
            ? saved with { Kind = session.Kind }
            : null);

    private void SaveHost(string address, string host) =>
        TryUpdate(address, saved => saved is { Approved: true } && saved.Host != host ? saved with { Host = host } : null);

    private bool TryUpdate(string address, Func<DeviceProfile?, DeviceProfile?> change)
    {
        try
        {
            _profiles.Update(address, change);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notice?.Invoke(new(MessageId.SettingsFailed, error.Message));
            return false;
        }
    }

    private PcSession? Find(string address)
    {
        lock (_gate) return _sessions.GetValueOrDefault(address);
    }

    private bool IsPaired(string address) => _profiles.For(address) is { IsPc: true, Approved: true };

    private bool IsLowerThan(string peerId) => string.CompareOrdinal(Id, peerId) < 0;

    private bool IsOpenedByLower(PcSession session) => session.IsOwn == IsLowerThan(DeviceProfile.PcIdOf(session.Device.Address));

    private PcHello Hello(PcPurpose purpose, string session, int? look = null) => new(PcHello.CurrentVersion, _name, purpose, session) { Look = look };

    private static async Task<PcHello> ReceiveReplyAsync(PcChannel channel, PcPurpose purpose, string session,
        CancellationToken cancellationToken, int? look = null)
    {
        var hello = await channel.ReceiveHelloAsync(cancellationToken).ConfigureAwait(false);
        return hello.Purpose == purpose && hello.Session == session && (look is null || hello.Look == look)
            ? hello
            : throw new InvalidDataException("The answer belongs to another connection.");
    }

    private static string NameOf(PcChannel channel, PcHello hello) => RemoteDevice.FromReportedName(channel.PeerId, hello.Name).Name;

    private CancellationTokenSource Timeout(TimeSpan limit)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(limit);
        return timeout;
    }

    private static bool IsConnectionError(Exception error) => error is IOException or SocketException or OperationCanceledException
        or ObjectDisposedException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException
        or System.Security.Authentication.AuthenticationException or CryptographicException;

    private sealed class StartedPairing(CancellationToken stop, CancellationToken cancelled) : IDisposable
    {
        private readonly CancellationTokenSource _source = CancellationTokenSource.CreateLinkedTokenSource(stop, cancelled);
        private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile string? _peerId;
        private volatile bool _crossed;

        public CancellationToken Token => _source.Token;
        public bool IsCrossed => _crossed;

        public string? PeerId
        {
            get => _peerId;
            set => _peerId = value;
        }

        public void CancelAfter(TimeSpan limit) => _source.CancelAfter(limit);

        public Task CrossAsync()
        {
            _crossed = true;
            try
            {
                _source.Cancel();
            }
            catch (ObjectDisposedException)
            {
                return Task.CompletedTask;
            }
            return _finished.Task;
        }

        public void Finish() => _finished.TrySetResult();

        public void Dispose() => _source.Dispose();
    }
}
