namespace LazyControl.Core;

internal sealed class RemoteFileStream(FilePaste paste, long size, Func<long, int, Task<ReadOnlyMemory<byte>>> fetch) : Stream
{
    private const int MaxPieces = 8;
    private readonly Queue<Piece> _pieces = new();
    private long _position;
    private long _next;

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => size;

    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        paste.ThrowIfStopped();
        if (_position >= size || buffer.Length == 0) return 0;
        while (_pieces.TryPeek(out var first) && !first.Contains(_position)) _pieces.Dequeue();
        if (_pieces.Count == 0) _next = _position;
        while (_pieces.Count < MaxPieces && _next < size)
        {
            var length = (int)Math.Min(FileReadRequest.MaxLength, size - _next);
            _pieces.Enqueue(new(_next, length, fetch(_next, length)));
            _next += length;
        }
        var piece = _pieces.Peek();
        var content = Result(piece.Content).Span[(int)(_position - piece.Start)..];
        var read = Math.Min(content.Length, buffer.Length);
        content[..read].CopyTo(buffer);
        _position += read;
        paste.Read(read);
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin) => Position = offset + origin switch
    {
        SeekOrigin.Begin => 0,
        SeekOrigin.Current => _position,
        _ => size
    };

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private ReadOnlyMemory<byte> Result(Task<ReadOnlyMemory<byte>> content)
    {
        try
        {
            return content.WaitAsync(paste.Stopped).GetAwaiter().GetResult();
        }
        catch (Exception error) when (error is FileReadException or OperationCanceledException)
        {
            throw new IOException("The other PC did not deliver the file.", error);
        }
    }

    private readonly record struct Piece(long Start, int Length, Task<ReadOnlyMemory<byte>> Content)
    {
        public bool Contains(long position) => position >= Start && position < Start + Length;
    }
}
