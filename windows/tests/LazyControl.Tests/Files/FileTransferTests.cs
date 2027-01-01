using System.Security.Cryptography;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class FileTransferTests : IDisposable
{
    private const string Id = "00112233445566778899aabbccddeeff";
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}");
    private readonly string _out;
    private readonly string _in;

    public FileTransferTests()
    {
        _out = Directory.CreateDirectory(Path.Combine(_root, "out")).FullName;
        _in = Path.Combine(_root, "in");
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task Files_and_folders_arrive_complete()
    {
        var big = Write("big.bin", 20_000_003);
        Write("folder/sub/small.txt", 5);
        Write("folder/empty.txt", 0);
        Directory.CreateDirectory(Path.Combine(_out, "folder", "nothing"));
        File.SetLastWriteTimeUtc(big, new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        File.WriteAllText(big + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.com\r\n");
        File.SetLastWriteTimeUtc(big, new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        var transfer = await RunAsync(Offer("big.bin", "folder"));

        Assert.Equal((FileTransferState.Done, null), (transfer.State, transfer.Problem));
        Assert.Equal((20_000_008L, 20_000_008L), (transfer.DoneBytes, transfer.TotalBytes));
        Assert.Equal(Hash(big), Hash(Path.Combine(_in, "big.bin")));
        Assert.Equal(new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Combine(_in, "big.bin")));
        Assert.Equal("[ZoneTransfer]\r\nZoneId=3\r\n", File.ReadAllText(Path.Combine(_in, "big.bin:Zone.Identifier")));
        Assert.Equal(5, new FileInfo(Path.Combine(_in, "folder", "sub", "small.txt")).Length);
        Assert.Equal(0, new FileInfo(Path.Combine(_in, "folder", "empty.txt")).Length);
        Assert.Equal("[ZoneTransfer]\r\nZoneId=3\r\n", File.ReadAllText(Path.Combine(_in, "folder", "empty.txt:Zone.Identifier")));
        Assert.True(Directory.Exists(Path.Combine(_in, "folder", "nothing")));
        AssertNothingLeft();
    }

    [Theory]
    [InlineData(null, 3)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    public void A_received_file_counts_as_from_the_internet_or_stricter(int? declared, int zone) =>
        Assert.Equal(zone, new FileItem("setup.exe", 1, 0, declared).ReceivedZone);

    [Fact]
    public async Task Many_small_files_arrive()
    {
        for (var number = 0; number < 3000; number++) Write($"many/{number % 20}/{number}.txt", number % 7);

        var transfer = await RunAsync(Offer("many"));

        Assert.Equal(FileTransferState.Done, transfer.State);
        Assert.Equal(3000, Directory.GetFiles(Path.Combine(_in, "many"), "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task An_existing_name_is_kept()
    {
        Write("a.tar.gz", 3);
        Write("folder.x/a", 1);
        await RunAsync(Offer("a.tar.gz", "folder.x"));
        var again = await RunAsync(Offer("a.tar.gz", "folder.x"));

        Assert.Equal([Path.Combine(_in, "a.tar (2).gz"), Path.Combine(_in, "folder.x (2)")], again.Published);
        Assert.Equal(4, Directory.GetFileSystemEntries(_in).Count(entry => !entry.EndsWith(".lazy-control-partial", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Links_and_other_names_are_left_out()
    {
        Write("folder/a.txt", 1);
        Write("secret/b.txt", 1);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
            $"/c mklink /J \"{Path.Combine(_out, "folder", "link")}\" \"{Path.Combine(_out, "secret")}\"") { CreateNoWindow = true })!.WaitForExit();
        Assert.True(Directory.Exists(Path.Combine(_out, "folder", "link")));
        File.WriteAllText(@"\\?\" + Path.Combine(_out, "folder", "ends with dot."), "x");

        var listing = await Offer("folder", "missing.txt").ListAsync();

        Assert.Equal(["folder", "folder/a.txt"], listing.List.Items.Select(item => item.Path));
        Assert.Equal(3, listing.LeftOut);
        File.Delete(@"\\?\" + Path.Combine(_out, "folder", "ends with dot."));
        Directory.Delete(Path.Combine(_out, "folder", "link"));
    }

    [Fact]
    public async Task A_changed_file_is_missing_and_the_others_arrive()
    {
        var changed = Write("folder/changed.bin", 3_000_000);
        Write("folder/same.bin", 10);
        var offer = Offer("folder");
        await offer.ListAsync();
        File.AppendAllText(changed, "x");

        var transfer = await RunAsync(offer);

        Assert.Equal((FileTransferState.Failed, FileTransferProblem.FilesMissing), (transfer.State, transfer.Problem));
        Assert.Equal(["folder/changed.bin"], transfer.Missing);
        Assert.Equal(["same.bin"], Directory.GetFiles(Path.Combine(_in, "folder")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task A_lost_connection_continues()
    {
        var big = Write("big.bin", 30_000_000);
        var offer = Offer("big.bin");
        var links = 0;
        Pair? pair = null;
        var transfer = new FileTransfer(offer.Id, _in, async cancellationToken =>
        {
            if (pair is { IsClosed: false } open) return open.Receiver;
            await Task.Delay(20, cancellationToken);
            lock (offer)
            {
                if (pair is null or { IsClosed: true }) pair = new(offer) { CloseAfter = ++links < 4 ? 7 : int.MaxValue };
                return pair.Receiver;
            }
        });

        Assert.Equal(FileTransferState.Done, await transfer.RunAsync());
        Assert.Equal(4, links);
        Assert.Equal(Hash(big), Hash(Path.Combine(_in, "big.bin")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_transfer_pauses_until_both_sides_let_it_go_on(bool pausesHere)
    {
        Write("big.bin", 60_000_000);
        var offer = Offer("big.bin");
        var pair = new Pair(offer) { DelayMs = 5 };
        var transfer = new FileTransfer(offer.Id, _in, _ => Task.FromResult(pair.Receiver));
        var running = transfer.RunAsync();
        await Until(() => transfer.DoneBytes > 0);

        if (pausesHere) transfer.PauseHere(true);
        else transfer.PauseThere(true);
        Assert.Equal(FileTransferState.Paused, transfer.State);
        var onTheirWay = 32L * FileReadRequest.MaxLength;
        var most = Math.Min(transfer.DoneBytes + onTheirWay, 59_999_999);
        Assert.InRange(await Settled(() => transfer.DoneBytes), 1, most);
        if (pausesHere) transfer.PauseHere(false);
        else transfer.PauseThere(false);

        Assert.Equal(FileTransferState.Done, await running);
    }

    [Fact]
    public async Task A_cancel_leaves_nothing_behind()
    {
        Write("folder/big.bin", 60_000_000);
        var offer = Offer("folder");
        var pair = new Pair(offer) { DelayMs = 5 };
        var transfer = new FileTransfer(offer.Id, _in, _ => Task.FromResult(pair.Receiver));
        var running = transfer.RunAsync();
        await Until(() => transfer.DoneBytes > 0);

        transfer.Cancel();

        Assert.Equal(FileTransferState.Cancelled, await running);
        AssertNothingLeft();
        Assert.Single(Directory.GetFileSystemEntries(_in));
    }

    [Theory]
    [InlineData("../a.txt")]
    [InlineData("missing/a.txt")]
    [InlineData("A.TXT", "a.txt")]
    [InlineData("a", "a/b")]
    [InlineData("nul")]
    public async Task A_hostile_list_writes_nothing(params string[] paths)
    {
        var items = paths.Select(path => new FileItem(path, 1, 0, null)).ToList();
        var link = Answering(message => new(PcMessageType.Items, PcJson.Write(new FileItems(message.AsList.Request, items, false))));

        var transfer = new FileTransfer(Id, _in, _ => Task.FromResult(link));

        Assert.Equal(FileTransferState.Failed, await transfer.RunAsync());
        Assert.Equal(FileTransferProblem.InvalidList, transfer.Problem);
        Assert.False(Directory.Exists(_in));
    }

    [Fact]
    public async Task A_file_that_does_not_fit_does_not_start()
    {
        var items = new[] { new FileItem("huge.bin", long.MaxValue, 0, null) };
        var link = Answering(message => new(PcMessageType.Items, PcJson.Write(new FileItems(message.AsList.Request, items, false))));

        var transfer = new FileTransfer(Id, _in, _ => Task.FromResult(link));

        Assert.Equal(FileTransferState.Failed, await transfer.RunAsync());
        Assert.Equal(FileTransferProblem.NoSpace, transfer.Problem);
        Assert.False(Directory.Exists(_in));
    }

    [Fact]
    public async Task A_long_list_comes_in_pages()
    {
        for (var number = 0; number < 1500; number++) Write($"{new string('n', 200)}/{number}", 0);
        var offer = Offer(new string('n', 200));
        var source = new FileSource(id => id == offer.Id ? offer : null);

        var first = (await source.AnswerAsync(new(PcMessageType.List, PcJson.Write(new FileListRequest(1, offer.Id, 0))))).AsItems;
        var past = (await source.AnswerAsync(new(PcMessageType.List, PcJson.Write(new FileListRequest(2, offer.Id, 90_000))))).AsItems;

        Assert.True(first.More);
        Assert.InRange(first.Items.Count, 500, 1400);
        Assert.Equal((0, false), (past.Items.Count, past.More));
        await RunAsync(offer);
        Assert.Equal(1500, Directory.GetFiles(Path.Combine(_in, new string('n', 200))).Length);
    }

    [Fact]
    public async Task A_source_gives_only_what_was_offered()
    {
        Write("folder/a.txt", 5);
        var offer = Offer("folder");
        var source = new FileSource(id => id == offer.Id ? offer : null);

        var unknown = await source.AnswerAsync(Read(1, Id, 1, 0, 5));
        Assert.Equal(new FileReadFailure(1, FileReadReason.Gone), unknown.AsReadFailed);
        Assert.Equal(PcMessageType.Bytes, (await source.AnswerAsync(Read(2, offer.Id, 1, 0, 5))).Type);
        await Assert.ThrowsAsync<InvalidDataException>(() => source.AnswerAsync(Read(3, offer.Id, 0, 0, 1)));
        await Assert.ThrowsAsync<InvalidDataException>(() => source.AnswerAsync(Read(4, offer.Id, 1, 1, 5)));
        await Assert.ThrowsAsync<InvalidDataException>(() => source.AnswerAsync(Read(5, offer.Id, 2, 0, 1)));
    }

    [Fact]
    public async Task A_link_keeps_its_limits()
    {
        var asked = new List<PcMessage>();
        var link = new FileLink(message => { lock (asked) asked.Add(message); return Task.CompletedTask; }, _ => throw new InvalidOperationException());
        for (var number = 0; number < 12; number++) _ = link.ReadAsync(Id, 0, 0, 1_048_576, default);
        Assert.Equal(8, asked.Count);

        link.InControl = true;
        link.Handle(Answer(asked[0].AsRead.Request, 1_048_576));
        await Task.Delay(50);
        Assert.Equal(8, asked.Count);
        for (var index = 1; index < 8; index++) link.Handle(Answer(asked[index].AsRead.Request, 1_048_576));
        await Until(() => asked.Count == 9);

        Assert.Throws<InvalidDataException>(() => link.Handle(Answer(asked[0].AsRead.Request, 1_048_576)));
        Assert.Throws<InvalidDataException>(() => link.Handle(Answer(asked[8].AsRead.Request, 7)));
    }

    [Fact]
    public async Task A_late_answer_to_a_cancelled_request_is_ignored()
    {
        PcMessage asked = default;
        var link = new FileLink(message => { asked = message; return Task.CompletedTask; }, _ => throw new InvalidOperationException());
        using var stop = new CancellationTokenSource();
        var reading = link.ReadAsync(Id, 0, 0, 3, stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);

        link.Handle(Answer(asked.AsRead.Request, 3));
        Assert.Throws<InvalidDataException>(() => link.Handle(Answer(asked.AsRead.Request, 3)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_full_disk_pauses_until_there_is_space(bool resumes)
    {
        Write("a.bin", 3_000_000);
        var offer = Offer("a.bin");
        var pair = new Pair(offer);
        var isFull = true;
        var transfer = new FileTransfer(offer.Id, _in, _ => Task.FromResult(pair.Receiver), (file, content, position, cancellationToken) =>
            isFull ? throw new IOException("full", unchecked((int)0x80070070)) : RandomAccess.WriteAsync(file, content, position, cancellationToken));
        var filled = 0;
        transfer.DiskFilled += () => Interlocked.Increment(ref filled);
        var running = transfer.RunAsync();
        await Until(() => transfer.State == FileTransferState.Paused && filled > 0);
        Assert.Equal(FileTransferProblem.DiskFull, transfer.Problem);

        isFull = false;
        if (resumes) transfer.PauseHere(false);
        else transfer.Cancel();

        Assert.Equal(resumes ? FileTransferState.Done : FileTransferState.Cancelled, await running);
        Assert.Null(transfer.Problem);
        Assert.Equal(resumes, File.Exists(Path.Combine(_in, "a.bin")));
    }

    [Fact]
    public async Task A_paused_transfer_can_be_cancelled_and_can_be_gone()
    {
        foreach (var isGone in new[] { false, true })
        {
            var transfer = new FileTransfer(Id, _in, _ => new TaskCompletionSource<FileLink>().Task);
            transfer.PauseHere(true);
            var running = transfer.RunAsync();
            if (isGone) transfer.EndAsGone();
            else transfer.Cancel();
            Assert.Equal(isGone ? FileTransferState.Failed : FileTransferState.Cancelled, await running.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(isGone ? FileTransferProblem.Gone : null, transfer.Problem);
        }
    }

    [Fact]
    public async Task A_closed_link_does_not_stop_a_cancel()
    {
        var closed = Answering(message => message);
        closed.Dispose();
        var transfer = new FileTransfer(Id, _in, _ => Task.FromResult(closed));
        var running = transfer.RunAsync();
        await Task.Delay(100);

        transfer.Cancel();

        Assert.Equal(FileTransferState.Cancelled, await running.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task A_missing_answer_counts_as_failed()
    {
        var link = new FileLink(_ => Task.CompletedTask, _ => throw new InvalidOperationException(), TimeSpan.FromMilliseconds(50));

        var error = await Assert.ThrowsAsync<FileReadException>(() => link.ReadAsync(Id, 0, 0, 1, default));

        Assert.Equal(FileReadReason.Unreadable, error.Reason);
    }

    [Fact]
    public async Task A_pc_that_does_not_read_answers_is_cut_off()
    {
        var link = new FileLink(_ => new TaskCompletionSource().Task, request => Task.FromResult(Answer(request.AsRead.Request, 1_048_576)));
        var isBroken = false;
        link.Broken += () => isBroken = true;
        for (uint number = 0; number < 20; number++)
        {
            link.Handle(Read(number, Id, 0, 0, 1_048_576));
            await Task.Delay(20);
        }

        await Until(() => isBroken);
    }

    [Fact]
    public async Task A_long_name_that_exists_is_shortened()
    {
        var name = new string('n', 251) + ".txt";
        File.WriteAllText(@"\\?\" + Path.Combine(_out, name), "x");
        await RunAsync(Offer(name));
        var again = await RunAsync(Offer(name));

        Assert.Equal([Path.Combine(_in, new string('n', 247) + " (2).txt")], again.Published);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_moved_is_missing_and_the_others_arrive()
    {
        Write("a.txt", 1);
        Write("held/b.txt", 1);
        Write("c.txt", 1);
        var offer = Offer("a.txt", "held", "c.txt");
        var pair = new Pair(offer);
        FileStream? held = null;
        var transfer = new FileTransfer(offer.Id, _in, _ => Task.FromResult(pair.Receiver), async (file, content, position, cancellationToken) =>
        {
            await RandomAccess.WriteAsync(file, content, position, cancellationToken);
            var folder = Path.Combine(_in, ".lazy-control-partial", offer.Id, "held");
            lock (offer)
                if (held is null && Directory.Exists(folder)) held = new(Path.Combine(folder, "scan"), FileMode.Create, FileAccess.Write, FileShare.None);
        });

        await transfer.RunAsync();
        held!.Dispose();

        Assert.Equal((FileTransferState.Failed, FileTransferProblem.FilesMissing), (transfer.State, transfer.Problem));
        Assert.Equal(["held"], transfer.Missing);
        Assert.Equal([Path.Combine(_in, "a.txt"), Path.Combine(_in, "c.txt")], transfer.Published);
        ReceivedFiles.DeleteLeftovers(_in);
    }

    [Fact]
    public void Too_many_requests_are_refused()
    {
        var link = new FileLink(_ => Task.CompletedTask, _ => new TaskCompletionSource<PcMessage>().Task);
        for (uint number = 0; number < 8; number++) link.Handle(Read(number, Id, 0, 0, 1_048_576));

        Assert.Throws<InvalidDataException>(() => link.Handle(Read(9, Id, 0, 0, 1)));
    }

    [Fact]
    public void Leftovers_are_deleted_and_nothing_else()
    {
        var partial = Path.Combine(_in, ".lazy-control-partial");
        Directory.CreateDirectory(Path.Combine(partial, Id, "folder"));
        Directory.CreateDirectory(Path.Combine(partial, "mine"));

        ReceivedFiles.DeleteLeftovers(_in);

        Assert.Equal(["mine"], Directory.GetFileSystemEntries(partial).Select(Path.GetFileName));
        ReceivedFiles.DeleteLeftovers(Path.Combine(_root, "missing"));
    }

    private static PcMessage Read(uint request, string id, int item, long position, int length) =>
        new(PcMessageType.Read, new FileReadRequest(request, id, item, position, length).Write());

    private static PcMessage Answer(uint request, int length) =>
        new(PcMessageType.Bytes, [.. BitConverter.GetBytes(request), .. new byte[length]]);

    private static FileLink Answering(Func<PcMessage, PcMessage> answer)
    {
        FileLink link = null!;
        link = new(message => { link.Handle(answer(message)); return Task.CompletedTask; }, _ => throw new InvalidOperationException());
        return link;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var tries = 0; !condition(); tries++)
        {
            Assert.True(tries < 500, "Waited too long.");
            await Task.Delay(10);
        }
    }

    private static async Task<long> Settled(Func<long> value)
    {
        var limit = Environment.TickCount64 + 3_000;
        while (true)
        {
            var before = value();
            await Task.Delay(300);
            if (value() == before) return before;
            Assert.True(Environment.TickCount64 < limit, "It did not stop.");
        }
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private void AssertNothingLeft() => Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_in, ".lazy-control-partial")));

    private async Task<FileTransfer> RunAsync(FileOffer offer)
    {
        var pair = new Pair(offer);
        var transfer = new FileTransfer(offer.Id, _in, _ => Task.FromResult(pair.Receiver));
        await transfer.RunAsync();
        return transfer;
    }

    private FileOffer Offer(params string[] names) =>
        new("pc:b", FileOfferKind.Send, names.Select(name => Path.Combine(_out, name)).ToList());

    private string Write(string name, int size)
    {
        var path = Path.Combine(_out, name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, RandomNumberGenerator.GetBytes(size));
        return path;
    }

    private sealed class Pair
    {
        private readonly FileLink _sender;
        private int _answers;

        public Pair(FileOffer offer)
        {
            var source = new FileSource(id => id == offer.Id ? offer : null);
            _sender = new(message => { Receive(message); return Task.CompletedTask; }, async request =>
            {
                if (DelayMs > 0) await Task.Delay(DelayMs);
                return await source.AnswerAsync(request);
            });
            Receiver = new(message => { _sender.Handle(message); return Task.CompletedTask; }, _ => throw new InvalidOperationException());
        }

        public FileLink Receiver { get; }
        public int CloseAfter { get; init; } = int.MaxValue;
        public int DelayMs { get; init; }
        public bool IsClosed { get; private set; }

        private void Receive(PcMessage message)
        {
            if (Interlocked.Increment(ref _answers) >= CloseAfter)
            {
                IsClosed = true;
                Receiver.Dispose();
            }
            else Receiver.Handle(message);
        }
    }
}
