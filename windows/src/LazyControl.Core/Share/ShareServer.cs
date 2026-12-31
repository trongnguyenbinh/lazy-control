using System.Net;
using System.Net.Sockets;

namespace LazyControl.Core;

public sealed record ShareLimits
{
    public TimeSpan RequestTime { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan SendTime { get; init; } = TimeSpan.FromSeconds(60);
    public int Connections { get; init; } = 32;
    public int ConnectionsPerDevice { get; init; } = 10;
}

public sealed class ShareServer : IDisposable
{
    private const int MaxHead = 8 * 1024;
    private const int PieceSize = 128 * 1024;
    private const int SendSize = 8 * 1024;
    private const int WaitingConnections = 16;
    private static readonly TimeSpan ExpiryCheck = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan AcceptPause = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ServingInterval = TimeSpan.FromSeconds(20);
    private readonly ShareLink _link;
    private readonly Func<Texts> _texts;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _life;
    private readonly ShareLimits _limits;
    private readonly long _started;
    private readonly ITimer _expiry;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly Dictionary<IPAddress, int> _connections = [];
    private Socket? _entrance;
    private bool _isClosed;
    private int _running;
    private int _finished;

    public ShareServer(ShareLink link, Func<Texts> texts, TimeProvider clock, TimeSpan life, ShareLimits limits)
    {
        _link = link;
        _texts = texts;
        _clock = clock;
        _life = life;
        _limits = limits;
        _started = clock.GetTimestamp();
        EndsAt = clock.GetUtcNow() + life;
        _expiry = clock.CreateTimer(_ => CloseWhenOver(), null, ExpiryCheck, ExpiryCheck);
    }

    public event Action? Changed;
    public event Action? Serving;

    public DateTimeOffset EndsAt { get; }

    public bool IsClosed
    {
        get
        {
            lock (_gate) return IsOver;
        }
    }

    public (int Running, int Finished) Downloads
    {
        get
        {
            lock (_gate) return (_running, _finished);
        }
    }

    private bool IsOver => _isClosed || _clock.GetElapsedTime(_started) >= _life;

    public IPEndPoint Listen(IPAddress address)
    {
        var entrance = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
        Socket? old;
        IPEndPoint here;
        try
        {
            entrance.Bind(new IPEndPoint(address, 0));
            entrance.Listen(WaitingConnections);
            here = (IPEndPoint)entrance.LocalEndPoint!;
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(IsOver, this);
                old = _entrance;
                _entrance = entrance;
            }
        }
        catch
        {
            entrance.Dispose();
            throw;
        }
        old?.Dispose();
        _ = AcceptAsync(entrance, here);
        return here;
    }

    public void Dispose()
    {
        Close();
        _stop.Cancel();
    }

    private void CloseWhenOver()
    {
        if (IsClosed) Close();
    }

    private void Close()
    {
        Socket? entrance;
        lock (_gate)
        {
            _isClosed = true;
            entrance = _entrance;
            _entrance = null;
        }
        _expiry.Dispose();
        entrance?.Dispose();
        Changed?.Invoke();
    }

    private async Task AcceptAsync(Socket entrance, IPEndPoint here)
    {
        while (true)
        {
            try
            {
                var visitor = await entrance.AcceptAsync().ConfigureAwait(false);
                _ = VisitAsync(visitor, here);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                await Task.Delay(AcceptPause).ConfigureAwait(false);
            }
        }
    }

    private async Task VisitAsync(Socket visitor, IPEndPoint here)
    {
        if (visitor.RemoteEndPoint is not IPEndPoint { Address: var device } || !TryEnter(device))
        {
            visitor.Close(0);
            return;
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        var visit = new Visit(visitor, limit);
        try
        {
            limit.CancelAfter(_limits.RequestTime);
            var head = await ReadHeadAsync(visit).ConfigureAwait(false);
            if (head is null) return;
            await AnswerAsync(visit, ShareRequest.Parse(head), here).ConfigureAwait(false);
            visit.IsAnswered = true;
            await FinishAsync(visit).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or SocketException or OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException)
        {
        }
        finally
        {
            if (visit.IsAnswered) visitor.Dispose();
            else visitor.Close(0);
            Leave(device, visit);
        }
    }

    private bool TryEnter(IPAddress device)
    {
        lock (_gate)
        {
            var count = _connections.GetValueOrDefault(device);
            if (_stop.IsCancellationRequested || count >= _limits.ConnectionsPerDevice || _connections.Values.Sum() >= _limits.Connections) return false;
            _connections[device] = count + 1;
            return true;
        }
    }

    private void Leave(IPAddress device, Visit visit)
    {
        lock (_gate)
        {
            if (--_connections[device] == 0) _connections.Remove(device);
            if (!visit.IsDownload) return;
            _running--;
        }
        Changed?.Invoke();
    }

    private static async Task<byte[]?> ReadHeadAsync(Visit visit)
    {
        var buffer = new byte[MaxHead];
        var filled = 0;
        while (filled < buffer.Length)
        {
            var count = await visit.Socket.ReceiveAsync(buffer.AsMemory(filled), visit.Limit.Token).ConfigureAwait(false);
            if (count == 0) return null;
            var from = Math.Max(0, filled - 3);
            filled += count;
            var end = buffer.AsSpan(from, filled - from).IndexOf("\r\n\r\n"u8);
            if (end >= 0) return buffer[..(from + end)];
        }
        return [];
    }

    private async Task AnswerAsync(Visit visit, ShareRequest? request, IPEndPoint here)
    {
        if (request is null)
        {
            await SendAsync(visit, ShareHead.For(HttpStatusCode.BadRequest, ShareHead.PageType, 0)).ConfigureAwait(false);
            return;
        }
        var isHead = request.Method == HttpMethod.Head.Method;
        var isKnown = (isHead || request.Method == HttpMethod.Get.Method) && request.Host == here.ToString();
        var target = isKnown ? _link.Find(request.Target) : null;
        if (target is null || IsClosed) await SendPageAsync(visit, HttpStatusCode.NotFound, SharePages.Unknown(_texts()), isHead).ConfigureAwait(false);
        else if (target.File is { } file) await SendFileAsync(visit, file, request, isHead).ConfigureAwait(false);
        else await SendPageAsync(visit, HttpStatusCode.OK, SharePages.Content(_link.Secret, _link.Content, _texts()), isHead).ConfigureAwait(false);
    }

    private async Task SendPageAsync(Visit visit, HttpStatusCode status, byte[] page, bool isHead)
    {
        await SendAsync(visit, ShareHead.For(status, ShareHead.PageType, page.Length)).ConfigureAwait(false);
        if (!isHead) await SendAsync(visit, page).ConfigureAwait(false);
    }

    private async Task SendFileAsync(Visit visit, SharedFile file, ShareRequest request, bool isHead)
    {
        using var content = file.Open();
        if (content is null)
        {
            await SendPageAsync(visit, HttpStatusCode.Gone, SharePages.Changed(_texts()), isHead).ConfigureAwait(false);
            return;
        }
        var isSameFile = request.IfRange is null || request.IfRange == _link.Tag;
        var range = isHead || !isSameFile ? null : ByteRange.Read(request.Range, file.Size);
        if (range is { IsOutside: true })
        {
            await SendAsync(visit, ShareHead.For(HttpStatusCode.RequestedRangeNotSatisfiable, ShareHead.PageType, 0, ("Content-Range", $"bytes */{file.Size}")))
                .ConfigureAwait(false);
            return;
        }
        var part = range ?? new(0, file.Size);
        var headers = new List<(string, string)> { ("Accept-Ranges", "bytes"), ("ETag", _link.Tag), ("Content-Disposition", ShareHead.Attachment(file.Name)) };
        if (range is not null) headers.Add(("Content-Range", $"bytes {part.First}-{part.First + part.Length - 1}/{file.Size}"));
        if (!isHead && !TryBeginDownload(visit)) return;
        await SendAsync(visit, ShareHead.For(range is null ? HttpStatusCode.OK : HttpStatusCode.PartialContent, ShareHead.FileType, part.Length, headers))
            .ConfigureAwait(false);
        if (isHead) return;

        var buffer = new byte[Math.Min(PieceSize, part.Length)];
        var end = part.First + part.Length;
        long? told = null;
        for (var position = part.First; position < end;)
        {
            if (told is not { } last || _clock.GetElapsedTime(last) >= ServingInterval)
            {
                told = _clock.GetTimestamp();
                Serving?.Invoke();
            }
            var piece = buffer.AsMemory(0, (int)Math.Min(buffer.Length, end - position));
            var count = await RandomAccess.ReadAsync(content, piece, position, visit.Limit.Token).ConfigureAwait(false);
            if (count == 0 || !file.IsUnchanged(content)) throw new IOException("The file has changed.");
            await SendAsync(visit, piece[..count]).ConfigureAwait(false);
            position += count;
        }
        if (end < file.Size) return;
        lock (_gate) _finished++;
    }

    private bool TryBeginDownload(Visit visit)
    {
        lock (_gate)
        {
            if (IsOver) return false;
            _running++;
            visit.IsDownload = true;
        }
        Changed?.Invoke();
        return true;
    }

    private async Task SendAsync(Visit visit, ReadOnlyMemory<byte> bytes)
    {
        while (bytes.Length > 0)
        {
            visit.Limit.CancelAfter(_limits.SendTime);
            var part = bytes[..Math.Min(SendSize, bytes.Length)];
            bytes = bytes[await visit.Socket.SendAsync(part, visit.Limit.Token).ConfigureAwait(false)..];
        }
    }

    private static async Task FinishAsync(Visit visit)
    {
        visit.Socket.Shutdown(SocketShutdown.Send);
        visit.Limit.CancelAfter(CloseTime);
        var rest = new byte[MaxHead];
        while (await visit.Socket.ReceiveAsync(rest, visit.Limit.Token).ConfigureAwait(false) > 0)
        {
        }
    }

    private sealed class Visit(Socket socket, CancellationTokenSource limit)
    {
        public Socket Socket => socket;
        public CancellationTokenSource Limit => limit;
        public bool IsAnswered { get; set; }
        public bool IsDownload { get; set; }
    }
}
