using System.Buffers.Binary;
using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Files;

public sealed class FilePauseTests : IDisposable
{
    private const int Piece = 1_048_576;
    private const string One = "11111111111111111111111111111111";
    private const string Two = "22222222222222222222222222222222";
    private readonly TestFolder _folder = new();
    private readonly Sender _sender = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APauseStopsThePiecesThatWaitForRoom(bool isHere)
    {
        var transfer = Transfer(One);
        var run = transfer.RunAsync();
        await Limits.Until(() => _sender.Asked(One).Length == 8);
        Pause(transfer, isHere, true);
        _sender.AnswerHeld();
        await Limits.Until(() => transfer.DoneBytes == 8 * Piece);
        await Task.Delay(200);
        Assert.Equal(8, _sender.Asked(One).Length);
        Assert.Equal(FileTransferState.Paused, transfer.State);

        _sender.AnswersAtOnce = true;
        Pause(transfer, isHere, false);
        await AssertCompleteAsync(transfer, run);
        Assert.Equal(12, _sender.Asked(One).Length);
        Assert.Equal(12, _sender.Asked(One).Distinct().Count());
    }

    [Fact]
    public async Task ATransferThatIsPausedManyTimesHasNoGaps()
    {
        var transfer = Transfer(One);
        var run = transfer.RunAsync();
        for (var round = 0; round < 100; round++)
        {
            transfer.PauseHere(true);
            _sender.AnswerHeld(1);
            await Task.Yield();
            transfer.PauseHere(false);
        }
        _sender.AnswersAtOnce = true;
        _sender.AnswerHeld();
        await AssertCompleteAsync(transfer, run);
        Assert.Equal(12, _sender.Asked(One).Distinct().Count());
        Assert.Equal(12, _sender.Asked(One).Length);
    }

    [Fact]
    public async Task AnotherTransferGetsTheRoomOfAPausedOne()
    {
        var paused = Transfer(One);
        var pausedRun = paused.RunAsync();
        await Limits.Until(() => _sender.Asked(One).Length == 8);
        paused.PauseHere(true);
        var other = Transfer(Two);
        var otherRun = other.RunAsync();
        await Task.Delay(50);
        Assert.Empty(_sender.Asked(Two));
        _sender.AnswerHeld(8);
        await Limits.Until(() => _sender.Asked(Two).Length == 8);
        Assert.Equal(8, _sender.Asked(One).Length);
        _sender.AnswersAtOnce = true;
        _sender.AnswerHeld();
        await AssertCompleteAsync(other, otherRun);
        Assert.Equal(8, _sender.Asked(One).Length);
        Assert.False(pausedRun.IsCompleted);

        paused.PauseHere(false);
        await AssertCompleteAsync(paused, pausedRun);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelEndsAPausedTransfer(bool isLinkLost)
    {
        var transfer = Transfer(One);
        var run = transfer.RunAsync();
        await Limits.Until(() => _sender.Asked(One).Length == 8);
        transfer.PauseHere(true);
        if (isLinkLost) _sender.Reconnect();
        else _sender.AnswerHeld();
        await Task.Delay(100);
        transfer.Cancel();
        Assert.Equal(FileTransferState.Cancelled, await run.WaitAsync(Limits.Wait));
        Assert.Equal(8, _sender.Asked(One).Length);
        Assert.Empty(Directory.EnumerateFiles(_folder.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ATransferGoesOnAfterTheLinkWasLostDuringAPause()
    {
        var transfer = Transfer(One);
        var run = transfer.RunAsync();
        await Limits.Until(() => _sender.Asked(One).Length == 8);
        transfer.PauseHere(true);
        _sender.Reconnect();
        await Task.Delay(200);
        Assert.Equal(8, _sender.Asked(One).Length);
        _sender.AnswersAtOnce = true;
        transfer.PauseHere(false);
        await AssertCompleteAsync(transfer, run);
        Assert.Equal(12, _sender.Asked(One).Distinct().Count());
    }

    [Fact]
    public async Task ALostLinkEndsTheWaitOfAPausedPiece()
    {
        var paused = new TaskCompletionSource();
        var link = _sender.Link;
        var read = link.ReadAsync(One, 0, 0, Piece, CancellationToken.None, () => paused.Task);
        await Task.Delay(50);
        Assert.False(read.IsCompleted);
        Assert.Empty(_sender.Asked(One));
        link.Dispose();
        await Assert.ThrowsAsync<IOException>(() => read.WaitAsync(Limits.Wait));
    }

    [Fact]
    public async Task APauseBeforeTheLinkConnectsHoldsTheList()
    {
        var connected = new TaskCompletionSource<FileLink>();
        var transfer = new FileTransfer(One, Path.Combine(_folder.Path, One), _ => connected.Task);
        var run = transfer.RunAsync();
        transfer.PauseHere(true);
        await Task.Run(() => connected.SetResult(_sender.Link));
        Assert.Equal(0, _sender.ListRequests);
        _sender.AnswersAtOnce = true;
        transfer.PauseHere(false);
        await AssertCompleteAsync(transfer, run);
        Assert.Equal(1, _sender.ListRequests);
    }

    [Fact]
    public void APauseThatMeetsAResumeHolds()
    {
        for (var round = 0; round < 20_000; round++)
        {
            var connections = 0;
            var transfer = new FileTransfer(One, _folder.Path, _ =>
            {
                connections++;
                return new TaskCompletionSource<FileLink>().Task;
            });
            transfer.PauseHere(true);
            Parallel.Invoke(() => transfer.PauseHere(false), () => transfer.PauseThere(true));
            _ = transfer.RunAsync();
            Assert.Equal(FileTransferState.Paused, transfer.State);
            Assert.Equal(0, connections);
        }
    }

    [Fact]
    public async Task AFullDiskKeepsItsReasonWhenItMeetsAResume()
    {
        var failures = 20_000;
        var withoutReason = 0;
        var transfer = new FileTransfer(One, Path.Combine(_folder.Path, One), _ => Task.FromResult(_sender.Link), (file, content, position, token) =>
            Interlocked.Decrement(ref failures) >= 0
                ? throw new IOException("full", unchecked((int)0x80070070))
                : RandomAccess.WriteAsync(file, content, position, token));
        transfer.DiskFilled += () =>
        {
            if (transfer.Problem != FileTransferProblem.DiskFull || !transfer.PausedHere) Interlocked.Increment(ref withoutReason);
            transfer.PauseHere(false);
        };
        _sender.AnswersAtOnce = true;
        await AssertCompleteAsync(transfer, transfer.RunAsync());
        Assert.Equal(0, withoutReason);
        Assert.Null(transfer.Problem);
    }

    private FileTransfer Transfer(string id) =>
        new(id, Path.Combine(_folder.Path, id), _ => Task.FromResult(_sender.Link));

    private static void Pause(FileTransfer transfer, bool isHere, bool isPaused)
    {
        if (isHere) transfer.PauseHere(isPaused);
        else transfer.PauseThere(isPaused);
    }

    private async Task AssertCompleteAsync(FileTransfer transfer, Task<FileTransferState> run)
    {
        Assert.Equal(FileTransferState.Done, await run.WaitAsync(TimeSpan.FromSeconds(20)));
        var file = Assert.Single(Directory.EnumerateFiles(transfer.Folder, "*", SearchOption.AllDirectories));
        var content = await File.ReadAllBytesAsync(file);
        Assert.True(Sender.Content(0, 12 * Piece).AsSpan().SequenceEqual(content));
    }

    private sealed class Sender
    {
        private readonly ConcurrentQueue<FileReadRequest> _asked = [];
        private readonly ConcurrentQueue<(FileLink Link, FileReadRequest Request)> _held = [];
        private volatile FileLink _link;

        public Sender() => _link = Open();

        public volatile bool AnswersAtOnce;

        public FileLink Link => _link;

        public int ListRequests;

        public long[] Asked(string id) => [.. _asked.Where(request => request.Id == id).Select(request => request.Position)];

        public void AnswerHeld(int count = int.MaxValue)
        {
            for (; count > 0 && _held.TryDequeue(out var held); count--) Answer(held.Link, held.Request);
        }

        public void Reconnect()
        {
            var old = _link;
            _held.Clear();
            _link = Open();
            old.Dispose();
        }

        public static byte[] Content(long position, int length)
        {
            var content = new byte[length];
            for (var index = 0; index < length; index++) content[index] = (byte)((position + index) * 2654435761 >> 24);
            return content;
        }

        private FileLink Open()
        {
            FileLink link = null!;
            link = new(message =>
            {
                if (message.Type == PcMessageType.List)
                {
                    Interlocked.Increment(ref ListRequests);
                    var items = new FileItems(message.AsList.Request, [new("one.bin", 12 * Piece, 1_700_000_000_000, null)], false);
                    link.Handle(new(PcMessageType.Items, PcJson.Write(items)));
                    return Task.CompletedTask;
                }
                _asked.Enqueue(message.AsRead);
                _held.Enqueue((link, message.AsRead));
                if (AnswersAtOnce) AnswerHeld();
                return Task.CompletedTask;
            }, _ => throw new InvalidOperationException());
            return link;
        }

        private static void Answer(FileLink link, FileReadRequest request)
        {
            var content = new byte[4 + request.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(content, request.Request);
            Content(request.Position, request.Length).CopyTo(content, 4);
            link.Handle(new(PcMessageType.Bytes, content));
        }
    }
}
