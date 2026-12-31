using System.Buffers.Binary;

namespace LazyControl.Core;

public sealed class FileReadException(FileReadReason reason) : Exception($"The other PC answered {reason}.")
{
    public FileReadReason Reason { get; } = reason;
}

public sealed class FileLink(Func<PcMessage, Task> send, Func<PcMessage, Task<PcMessage>> answer, TimeSpan? answerLimit = null)
    : IDisposable
{
    private const int MaxRequests = 32;
    private const int MaxBytes = 8_388_608;
    private const int MaxBytesInControl = 1_048_576;
    private const int MaxUnsentBytes = 2 * MaxBytes;
    private const int UnsentOverhead = 1024;
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(30);
    private readonly TimeSpan _answerLimit = answerLimit ?? AnswerLimit;
    private readonly object _gate = new();
    private readonly Dictionary<uint, Request> _requests = [];
    private TaskCompletionSource _freed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private uint _lastNumber;
    private int _openBytes;
    private int _servedRequests;
    private int _servedBytes;
    private int _unsentBytes;
    private bool _closed;

    public bool InControl { get; set; }

    public bool IsClosed
    {
        get
        {
            lock (_gate) return _closed;
        }
    }

    public async Task<FileItems> ListAsync(string id, int from, CancellationToken cancellationToken, Func<Task>? resumed = null)
    {
        var message = await AskAsync(0, number => new(PcMessageType.List, PcJson.Write(new FileListRequest(number, id, from))), cancellationToken,
            resumed).ConfigureAwait(false);
        return message.AsItems;
    }

    public async Task<ReadOnlyMemory<byte>> ReadAsync(string id, int item, long position, int length, CancellationToken cancellationToken,
        Func<Task>? resumed = null)
    {
        var message = await AskAsync(length,
            number => new(PcMessageType.Read, new FileReadRequest(number, id, item, position, length).Write()), cancellationToken, resumed)
            .ConfigureAwait(false);
        return message.AsBytes.Content;
    }

    public void Handle(PcMessage message)
    {
        switch (message.Type)
        {
            case PcMessageType.List:
                Serve(message, 0);
                break;
            case PcMessageType.Read:
                Serve(message, message.AsRead.Length);
                break;
            case PcMessageType.Items:
                Complete(message.AsItems.Request, message, request => request.Length == 0);
                break;
            case PcMessageType.Bytes:
                Complete(message.AsBytes.Request, message, request => request.Length == message.AsBytes.Content.Length);
                break;
            case PcMessageType.ReadFailed:
                Complete(message.AsReadFailed.Request, message, _ => true);
                break;
            default:
                throw new InvalidDataException($"{message.Type} does not belong on the files connection.");
        }
    }

    public void Dispose() => Close(new IOException("The files connection closed."));

    public void Close(Exception reason)
    {
        List<Request> open;
        lock (_gate)
        {
            _closed = true;
            open = [.. _requests.Values];
            _freed.TrySetResult();
        }
        foreach (var request in open) request.Answer.TrySetException(reason);
    }

    private async Task<PcMessage> AskAsync(int length, Func<uint, PcMessage> build, CancellationToken cancellationToken, Func<Task>? resumed)
    {
        var request = new Request(length, new(TaskCreationOptions.RunContinuationsAsynchronously));
        var number = await OpenAsync(request, cancellationToken, resumed).ConfigureAwait(false);
        try
        {
            await send(build(number)).ConfigureAwait(false);
            var message = await request.Answer.Task.WaitAsync(_answerLimit, cancellationToken).ConfigureAwait(false);
            Free(number);
            return message.Type == PcMessageType.ReadFailed ? throw new FileReadException(message.AsReadFailed.Reason) : message;
        }
        catch (TimeoutException)
        {
            throw new FileReadException(FileReadReason.Unreadable);
        }
    }

    private async Task<uint> OpenAsync(Request request, CancellationToken cancellationToken, Func<Task>? resumed)
    {
        while (true)
        {
            Task changed;
            lock (_gate)
            {
                if (_closed) throw new IOException("The files connection closed.");
                var resuming = resumed?.Invoke() ?? Task.CompletedTask;
                var limit = InControl ? MaxBytesInControl : MaxBytes;
                if (resuming.IsCompleted && _requests.Count < MaxRequests && _openBytes + request.Length <= limit)
                {
                    _openBytes += request.Length;
                    while (_requests.ContainsKey(++_lastNumber)) { }
                    _requests.Add(_lastNumber, request);
                    return _lastNumber;
                }
                changed = resuming.IsCompleted ? _freed.Task : Task.WhenAny(resuming, _freed.Task);
            }
            await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private void Complete(uint number, PcMessage message, Func<Request, bool> fits)
    {
        Request? request;
        lock (_gate) _requests.TryGetValue(number, out request);
        if (request is null || !fits(request)) throw new InvalidDataException("The answer does not fit an open request.");
        Free(number);
        request.Answer.TrySetResult(message);
    }

    private void Free(uint number)
    {
        TaskCompletionSource freed;
        lock (_gate)
        {
            if (!_requests.Remove(number, out var request)) return;
            _openBytes -= request.Length;
            freed = _freed;
            _freed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        freed.TrySetResult();
    }

    private void Serve(PcMessage message, int length)
    {
        lock (_gate)
        {
            if (_servedRequests == MaxRequests || _servedBytes + length > MaxBytes)
                throw new InvalidDataException("The other PC has too many open requests.");
            _servedRequests++;
            _servedBytes += length;
        }
        _ = Task.Run(() => AnswerAsync(message, length));
    }

    private async Task AnswerAsync(PcMessage message, int length)
    {
        try
        {
            var reply = await answer(message).ConfigureAwait(false);
            var size = reply.Content.Length + UnsentOverhead;
            lock (_gate)
            {
                _servedRequests--;
                _servedBytes -= length;
                _unsentBytes += size;
                if (_unsentBytes > MaxUnsentBytes) throw new InvalidDataException("The other PC does not read the answers.");
            }
            await send(reply).ConfigureAwait(false);
            lock (_gate) _unsentBytes -= size;
        }
        catch (Exception)
        {
            Break();
        }
    }

    public void Break() => Broken?.Invoke();

    public event Action? Broken;

    private sealed record Request(int Length, TaskCompletionSource<PcMessage> Answer);
}
