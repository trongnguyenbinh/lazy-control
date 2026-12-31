using System.Net;
using System.Security.Cryptography;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class FileSharingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}");
    private readonly List<Pc> _pcs = [];

    public void Dispose()
    {
        foreach (var pc in _pcs) pc.Dispose();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public async Task Files_go_in_both_directions_at_once()
    {
        var (a, b) = await SharingAsync();
        var (first, second) = (a.Write("one.bin", 20_000_000), b.Write("two.bin", 20_000_000));

        Assert.True(a.Files.Send(b.Address, [first]));
        Assert.True(b.Files.Send(a.Address, [second]));

        await Until(() => Ended(a, 2) && Ended(b, 2));
        Assert.All(a.Files.Exchanges.Concat(b.Files.Exchanges), info => Assert.Equal((FileExchangeState.Done, 20_000_000L), (info.State, info.DoneBytes)));
        Assert.Equal(Hash(first), Hash(Path.Combine(b.Folder, "one.bin")));
        Assert.Equal(Hash(second), Hash(Path.Combine(a.Folder, "two.bin")));
        Assert.Contains(b.Notices, notice => notice == new StatusMessage(MessageId.FilesArrived, "A"));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Both_permissions_are_needed(bool receives, bool sends)
    {
        var (a, b) = await SharingAsync(receives, sends);
        var file = a.Write("one.txt", 10);

        Assert.Equal(receives, a.Files.Send(b.Address, [file]));
        if (!receives)
        {
            Assert.Empty(a.Files.Receivers);
            return;
        }
        await Until(() => Ended(a, 1));

        Assert.Equal(FileExchangeState.Refused, a.Files.Exchanges[0].State);
        Assert.Empty(b.Files.Exchanges);
        Assert.False(Directory.Exists(b.Folder));
        Assert.Contains(a.Notices, notice => notice == new StatusMessage(MessageId.FilesRefused, "B"));
    }

    [Fact]
    public async Task Nothing_is_sent_while_files_are_off_at_one_pc()
    {
        var (a, b) = await SharingAsync();
        b.Files.SetOn(false);
        await Until(() => a.Files.Receivers.Count == 0);

        Assert.False(a.Files.Send(b.Address, [a.Write("one.txt", 10)]));

        b.Files.SetOn(true);
        await Until(() => a.Files.Receivers.Count == 1);
        Assert.True(a.Files.Send(b.Address, [a.Write("one.txt", 10)]));
        await Until(() => Ended(b, 1));
        Assert.Equal(FileExchangeState.Done, b.Files.Exchanges[0].State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Either_side_pauses_resumes_and_cancels(bool byReceiver)
    {
        var (a, b) = await SharingAsync();
        await StartBigAsync(a, b);
        var (own, other) = byReceiver ? (b, a) : (a, b);
        var number = own.Files.Exchanges[0].Number;

        own.Files.Pause(number, true);
        await Until(() => other.Files.Exchanges[0].State == FileExchangeState.Paused);
        Assert.Equal((FileExchangeState.Paused, true), (own.Files.Exchanges[0].State, own.Files.Exchanges[0].PausedHere));
        Assert.False(other.Files.Exchanges[0].PausedHere);
        await Task.Delay(500);
        var done = b.Files.Exchanges[0].DoneBytes;
        await Task.Delay(200);
        Assert.Equal(done, b.Files.Exchanges[0].DoneBytes);

        own.Files.Pause(number, false);
        await Until(() => b.Files.Exchanges[0].DoneBytes > done);
        own.Files.Cancel(number);
        await Until(() => Ended(a, 1) && Ended(b, 1));
        Assert.Equal((FileExchangeState.Cancelled, FileExchangeState.Cancelled), (a.Files.Exchanges[0].State, b.Files.Exchanges[0].State));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(b.Folder, ".lazy-control-partial")));
        Assert.Single(Directory.GetFileSystemEntries(b.Folder));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_broken_link_continues_the_transfer(bool isPaused)
    {
        var (a, b) = await SharingAsync();
        var file = await StartBigAsync(a, b);
        if (isPaused) a.Files.Pause(a.Files.Exchanges[0].Number, true);

        a.Network.Dispose();
        await Until(() => b.Files.Receivers.Count == 0 && a.Files.Receivers.Count == 0);
        if (!isPaused) await Until(() => b.Files.Exchanges[0].State == FileExchangeState.Waiting);
        a.StartNetwork();
        await Until(() => a.Files.Receivers.Count == 1 && b.Files.Receivers.Count == 1);
        if (isPaused)
        {
            await Until(() => b.Files.Exchanges[0].State == FileExchangeState.Paused);
            await Task.Delay(300);
            Assert.False(Ended(b, 1));
            a.Files.Pause(a.Files.Exchanges[0].Number, false);
        }

        await Until(() => Ended(a, 1) && Ended(b, 1));
        Assert.Equal(FileExchangeState.Done, b.Files.Exchanges[0].State);
        Assert.Equal(Hash(file), Hash(Path.Combine(b.Folder, "big.bin")));
    }

    [Fact]
    public async Task A_sender_that_was_closed_ends_the_transfer()
    {
        var (a, b) = await SharingAsync();
        await StartBigAsync(a, b);

        a.Restart();

        await Until(() => Ended(b, 1));
        Assert.Equal((FileExchangeState.Failed, FileTransferProblem.Gone), (b.Files.Exchanges[0].State, b.Files.Exchanges[0].Problem));
    }

    [Fact]
    public async Task A_receiver_that_was_closed_ends_the_transfer()
    {
        var (a, b) = await SharingAsync();
        await StartBigAsync(a, b);

        b.Restart();

        await Until(() => Ended(a, 1));
        Assert.Equal(FileExchangeState.Cancelled, a.Files.Exchanges[0].State);
        Assert.Empty(b.Files.Exchanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Taking_a_permission_away_ends_the_transfer(bool bySender)
    {
        var (a, b) = await SharingAsync();
        await StartBigAsync(a, b);

        if (bySender) a.Profiles.Update(b.Address, saved => saved!.WithReceivesFiles(false));
        else b.Profiles.Update(a.Address, saved => saved!.WithSendsFiles(false));

        await Until(() => Ended(a, 1) && Ended(b, 1));
        Assert.Equal(FileExchangeState.Cancelled, a.Files.Exchanges[0].State);
        Assert.False(File.Exists(Path.Combine(b.Folder, "big.bin")));
    }

    [Fact]
    public async Task Turning_files_off_ends_all_transfers()
    {
        var (a, b) = await SharingAsync();
        await StartBigAsync(a, b);

        a.Files.SetOn(false);

        await Until(() => Ended(a, 1) && Ended(b, 1));
        Assert.Equal((FileExchangeState.Cancelled, FileExchangeState.Cancelled), (a.Files.Exchanges[0].State, b.Files.Exchanges[0].State));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Closing_an_app_tells_the_other_pc(bool isSender)
    {
        var (a, b) = await SharingAsync();
        await StartBigAsync(a, b);
        var (closed, other) = isSender ? (a, b) : (b, a);

        closed.Files.Dispose();

        await Until(() => Ended(other, 1));
        Assert.Equal(isSender ? FileExchangeState.Failed : FileExchangeState.Cancelled, other.Files.Exchanges[0].State);
    }

    [Fact]
    public async Task Paths_that_are_not_paths_are_left_out()
    {
        var listing = await new FileOffer("pc:b", FileOfferKind.Send, ["", "a\0b", "relative.txt"]).ListAsync();

        Assert.Equal((0, 3), (listing.List.Items.Count, listing.LeftOut));
    }

    [Fact]
    public async Task A_pause_before_the_offer_holds_at_both()
    {
        var (a, b) = await SharingAsync();
        for (var number = 0; number < 300; number++) a.Write($"{number}.bin", 100_000);

        a.Files.Send(b.Address, Enumerable.Range(0, 300).Select(number => Path.Combine(_root, "A", $"{number}.bin")).ToList());
        a.Files.Pause(a.Files.Exchanges[0].Number, true);

        await Until(() => b.Files.Exchanges.Count == 1 && b.Files.Exchanges[0].State == FileExchangeState.Paused);
        await Task.Delay(300);
        Assert.False(Ended(b, 1));
        a.Files.Pause(a.Files.Exchanges[0].Number, false);
        await Until(() => Ended(a, 1) && Ended(b, 1));
        Assert.Equal(FileExchangeState.Done, b.Files.Exchanges[0].State);
    }

    [Fact]
    public async Task The_sender_does_not_guess_why_the_other_pc_failed()
    {
        var (a, b) = await SharingAsync();
        File.WriteAllText(b.Folder, "a file where the folder should be");

        a.Files.Send(b.Address, [a.Write("one.txt", 10)]);

        await Until(() => Ended(a, 1) && Ended(b, 1));
        Assert.Equal((FileExchangeState.Failed, (FileTransferProblem?)null), (a.Files.Exchanges[0].State, a.Files.Exchanges[0].Problem));
        Assert.Equal((FileExchangeState.Failed, FileTransferProblem.FolderUnavailable), (b.Files.Exchanges[0].State, b.Files.Exchanges[0].Problem));
    }

    [Theory]
    [InlineData("a\u0001b.txt", "ab.txt")]
    [InlineData("\u0001", "?")]
    public void The_name_of_an_offer_is_cleaned(string name, string shown)
    {
        Assert.Equal(shown, new FileOfferMessage("00112233445566778899aabbccddeeff", FileOfferKind.Send, 1, name, false).ShownName);
        Assert.Equal(255, new FileOfferMessage("00112233445566778899aabbccddeeff", FileOfferKind.Send, 1, new string('n', 300), false).ShownName.Length);
    }

    [Fact]
    public async Task Files_that_do_not_exist_fail_without_an_offer()
    {
        var (a, b) = await SharingAsync();

        Assert.True(a.Files.Send(b.Address, [Path.Combine(_root, "missing.txt")]));

        await Until(() => Ended(a, 1));
        Assert.Equal((FileExchangeState.Failed, 1), (a.Files.Exchanges[0].State, a.Files.Exchanges[0].LeftOut));
        Assert.Empty(b.Files.Exchanges);
        a.Files.Remove(a.Files.Exchanges[0].Number);
        Assert.Empty(a.Files.Exchanges);
    }

    [Fact]
    public async Task An_offer_can_be_read_only_by_the_pc_it_was_made_to()
    {
        var (a, b) = await SharingAsync();
        await StartBigAsync(a, b);
        a.Files.Pause(a.Files.Exchanges[0].Number, true);
        var id = (await b.LastOffer.Task).Id;
        var answers = new List<PcMessage>();
        var c = Add("C");
        a.Profiles.Save(new DeviceProfile(c.Address, "C") { Approved = true, ReceivesFiles = true });

        using var other = a.Port.OpenFiles!(c.Address, message => { lock (answers) answers.Add(message); return Task.CompletedTask; });
        other.Handle(new(PcMessageType.Read, new FileReadRequest(1, id, 0, 0, 10).Write()));

        await Until(() => answers.Count == 1);
        Assert.Equal(new FileReadFailure(1, FileReadReason.Gone), answers[0].AsReadFailed);
    }

    private static async Task<int> ShelveAsync(Pc a, Pc b, string file)
    {
        Assert.True(a.Files.Shelve([file]));
        await Until(() => b.Files.Shelf.Count == 1);
        return b.Files.Shelf[0].Number;
    }

    [Fact]
    public async Task A_shelf_shows_files_and_gives_them_on_request_more_than_once()
    {
        var (a, b) = await SharingAsync();
        var file = a.Write("one.bin", 3_000_000);

        var number = await ShelveAsync(a, b, file);
        await Task.Delay(200);
        Assert.Equal((a.Address, "one.bin", 1, false), (b.Files.Shelf[0].Address, b.Files.Shelf[0].Name, b.Files.Shelf[0].Count, b.Files.Shelf[0].IsFetching));
        Assert.Equal((null, "one.bin"), (a.Files.Shelf[0].Address, a.Files.Shelf[0].Name));
        Assert.Empty(b.Files.Exchanges);
        Assert.False(Directory.Exists(b.Folder));

        var serving = 0;
        a.Files.Serving += () => serving++;
        b.Files.Fetch(number);
        await Until(() => Ended(b, 1));
        Assert.Equal(1, serving);
        b.Files.Fetch(number);
        await Until(() => Ended(b, 2));

        Assert.All(b.Files.Exchanges, info => Assert.Equal(FileExchangeState.Done, info.State));
        Assert.Equal(Hash(file), Hash(Path.Combine(b.Folder, "one (2).bin")));
        Assert.Empty(a.Files.Exchanges);
        Assert.Single(b.Files.Shelf);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Either_side_takes_files_off_the_shelf(bool bySender)
    {
        var (a, b) = await SharingAsync();
        var number = await ShelveAsync(a, b, a.Write("one.txt", 10));

        if (bySender) a.Files.Unshelve(a.Files.Shelf[0].Number);
        else b.Files.Unshelve(number);

        await Until(() => b.Files.Shelf.Count == 0);
        Assert.Equal(bySender ? 0 : 1, a.Files.Shelf.Count);
        a.Network.Dispose();
        await Until(() => b.Files.Receivers.Count == 0 && a.Files.Receivers.Count == 0);
        a.StartNetwork();
        await Until(() => b.Files.Receivers.Count == 1);
        await Task.Delay(500);
        Assert.Empty(b.Files.Shelf);
    }

    [Fact]
    public async Task A_cancelled_fetch_leaves_the_files_on_the_shelf()
    {
        var (a, b) = await SharingAsync();
        var number = await ShelveAsync(a, b, a.Write("big.bin", 150_000_000));
        b.Files.Fetch(number);
        await Until(() => b.Files.Exchanges.Count == 1 && b.Files.Exchanges[0].DoneBytes > 0);
        Assert.True(b.Files.Shelf[0].IsFetching);

        b.Files.Cancel(b.Files.Exchanges[0].Number);
        await Until(() => Ended(b, 1));
        b.Files.Fetch(number);

        await Until(() => Ended(b, 2));
        Assert.Equal([FileExchangeState.Done, FileExchangeState.Cancelled], b.Files.Exchanges.Select(info => info.State));
    }

    [Fact]
    public async Task A_shelf_survives_a_lost_link_and_ends_with_its_app()
    {
        var (a, b) = await SharingAsync();
        var number = await ShelveAsync(a, b, a.Write("one.txt", 10));

        a.Network.Dispose();
        await Until(() => b.Files.Receivers.Count == 0 && a.Files.Receivers.Count == 0);
        a.StartNetwork();
        await Until(() => b.Files.Receivers.Count == 1);
        await Task.Delay(5500);
        Assert.Equal(number, Assert.Single(b.Files.Shelf).Number);

        a.Restart();
        await Until(() => b.Files.Shelf.Count == 0);
    }

    [Fact]
    public async Task A_shelf_reaches_a_pc_that_is_allowed_later()
    {
        var (a, b) = await SharingAsync(receives: false);
        Assert.True(a.Files.Shelve([a.Write("one.txt", 10)]));
        await Task.Delay(300);
        Assert.Empty(b.Files.Shelf);

        a.Profiles.Update(b.Address, saved => saved!.WithReceivesFiles(true));
        await Until(() => b.Files.Shelf.Count == 1);

        a.Profiles.Update(b.Address, saved => saved!.WithReceivesFiles(false));
        await Until(() => b.Files.Shelf.Count == 0);
    }

    [Fact]
    public async Task A_shelf_is_ignored_without_permission_and_ends_with_the_switch()
    {
        var (a, b) = await SharingAsync(sends: false);
        Assert.True(a.Files.Shelve([a.Write("one.txt", 10)]));
        await Task.Delay(500);
        Assert.Empty(b.Files.Shelf);

        a.Files.SetOn(false);
        Assert.Empty(a.Files.Shelf);
        Assert.False(a.Files.Shelve([a.Write("one.txt", 10)]));
    }

    [Fact]
    public async Task A_file_that_changed_on_the_shelf_is_reported()
    {
        var (a, b) = await SharingAsync();
        var number = await ShelveAsync(a, b, a.Write("one.txt", 10));
        a.Write("one.txt", 11);

        b.Files.Fetch(number);

        await Until(() => Ended(b, 1));
        Assert.Equal((FileExchangeState.Failed, FileTransferProblem.FilesMissing), (b.Files.Exchanges[0].State, b.Files.Exchanges[0].Problem));
        Assert.Equal(["one.txt"], b.Files.Exchanges[0].Missing);
    }

    [Fact]
    public async Task Closing_the_app_during_a_fetch_keeps_the_entry()
    {
        var (a, b) = await SharingAsync();
        b.Files.Fetch(await ShelveAsync(a, b, a.Write("big.bin", 150_000_000)));
        await Until(() => b.Files.Exchanges.Count == 1 && b.Files.Exchanges[0].DoneBytes > 0);

        b.Files.Dispose();
        b.Restart();

        await Until(() => b.Files.Shelf.Count == 1);
    }

    [Fact]
    public async Task A_shelf_shows_up_when_the_receiver_allows_it_later()
    {
        var (a, b) = await SharingAsync(sends: false);
        Assert.True(a.Files.Shelve([a.Write("one.txt", 10)]));
        await Task.Delay(500);
        Assert.Empty(b.Files.Shelf);

        b.Profiles.Update(a.Address, saved => saved!.WithSendsFiles(true));
        Assert.Single(b.Files.Shelf);

        b.Profiles.Update(a.Address, saved => saved!.WithSendsFiles(false));
        Assert.Empty(b.Files.Shelf);
    }

    [Fact]
    public async Task Files_that_cannot_be_read_are_reported_on_the_shelf()
    {
        var (a, b) = await SharingAsync();

        Assert.True(a.Files.Shelve([Path.Combine(_root, "missing.txt")]));

        await Until(() => a.Notices.Contains(new StatusMessage(MessageId.OfferIncomplete, "B")));
        Assert.Empty(b.Files.Shelf);
    }

    [Theory]
    [InlineData("""["C:\\\\a.txt","D:\\\\b"]""", 2)]
    [InlineData("""["C:\\\\a.txt",null]""", 0)]
    [InlineData("""["a.txt"]""", 0)]
    [InlineData("[]", 0)]
    [InlineData("null", 0)]
    [InlineData("{", 0)]
    [InlineData("", 0)]
    public void Paths_from_the_pipe_are_checked(string content, int count) =>
        Assert.Equal(count, SentPaths.Read(System.Text.Encoding.UTF8.GetBytes(content)).Count);

    private async Task<(Pc A, Pc B)> CopyingAsync(bool clipboard = true)
    {
        var (a, b) = await SharingAsync();
        a.Profiles.Update(b.Address, saved => saved!.WithReceivesClipboard(clipboard));
        b.Profiles.Update(a.Address, saved => saved!.WithSendsClipboard(true));
        b.Files.CopyArrived += b.Copies.Enqueue;
        return (a, b);
    }

    private static async Task<RemoteFiles> CopyAsync(Pc a, Pc b, params string[] paths)
    {
        var before = b.Copies.Count;
        a.Files.Copied(paths);
        await Until(() => b.Copies.Count > before);
        return b.Copies.Last();
    }

    private static byte[] ReadAll(Stream stream)
    {
        var content = new MemoryStream();
        stream.CopyTo(content, 262_144);
        return content.ToArray();
    }

    [Fact]
    public async Task Copied_files_are_read_on_request()
    {
        var (a, b) = await CopyingAsync();
        var file = a.Write("one.bin", 20_000_001);
        var files = await CopyAsync(a, b, file, a.Write("empty.txt", 0));

        Assert.Equal(("one.bin", 2, true), (files.Name, files.Count, files.IsCurrent));
        Assert.Empty(b.Files.Exchanges);
        Assert.Equal(["one.bin", "empty.txt"], files.List().Select(item => item.Path));
        using var stream = files.Open(0);
        Assert.Equal(20_000_001, stream.Length);
        Assert.Equal(File.ReadAllBytes(file), ReadAll(stream));
        Assert.Empty(ReadAll(files.Open(1)));
        Assert.Equal(FileExchangeState.Running, Assert.Single(b.Files.Exchanges).State);
        Assert.False(b.Files.Exchanges[0].CanPause);

        files.Finish(true);

        Assert.Equal((FileExchangeState.Done, 20_000_001L), (b.Files.Exchanges[0].State, b.Files.Exchanges[0].DoneBytes));
        Assert.Empty(a.Files.Exchanges);
        stream.Position = 10_000_000;
        Assert.Equal(File.ReadAllBytes(file)[10_000_000], (byte)stream.ReadByte());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Copied_files_need_the_clipboard_permission_at_both(bool receives, bool sends)
    {
        var (a, b) = await CopyingAsync(receives);
        b.Profiles.Update(a.Address, saved => saved!.WithSendsClipboard(sends));

        a.Files.Copied([a.Write("one.txt", 10)]);
        await Task.Delay(500);

        Assert.Equal(receives, a.Files.HasCopied);
        Assert.Empty(b.Copies);
    }

    [Fact]
    public async Task A_new_copy_replaces_the_earlier_one()
    {
        var (a, b) = await CopyingAsync();
        var first = await CopyAsync(a, b, a.Write("one.txt", 10));
        var second = await CopyAsync(a, b, a.Write("two.txt", 10));
        Assert.False(first.IsCurrent);
        Assert.True(second.IsCurrent);
        await Until(() => Fails(() => first.List()));

        a.Files.Copied([]);

        await Until(() => !second.IsCurrent);
        Assert.False(a.Files.HasCopied);
    }

    [Fact]
    public async Task A_running_paste_goes_on_after_a_new_copy()
    {
        var (a, b) = await CopyingAsync();
        var file = a.Write("one.bin", 30_000_000);
        var files = await CopyAsync(a, b, file);
        files.List();
        using var stream = files.Open(0);
        var start = new byte[1000];
        stream.ReadExactly(start);

        a.Files.Copied([]);
        await Until(() => !files.IsCurrent);

        Assert.Equal(File.ReadAllBytes(file), (byte[])[.. start, .. ReadAll(stream)]);
    }

    [Fact]
    public async Task A_paste_goes_on_after_a_lost_link()
    {
        var (a, b) = await CopyingAsync();
        var file = a.Write("one.bin", 30_000_000);
        var files = await CopyAsync(a, b, file);
        files.List();
        using var stream = files.Open(0);
        var start = new byte[1000];
        stream.ReadExactly(start);

        a.Network.Dispose();
        await Until(() => b.Files.Receivers.Count == 0 && a.Files.Receivers.Count == 0);
        a.StartNetwork();

        Assert.Equal(File.ReadAllBytes(file), (byte[])[.. start, .. await Task.Run(() => ReadAll(stream))]);
        Assert.True(files.IsCurrent);
        Assert.Single(b.Copies);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("permission")]
    [InlineData("switch")]
    [InlineData("other")]
    public async Task A_paste_can_be_ended(string how)
    {
        var (a, b) = await CopyingAsync();
        var files = await CopyAsync(a, b, a.Write("one.bin", 30_000_000));
        files.List();
        using var stream = files.Open(0);
        stream.ReadExactly(new byte[1000]);

        if (how == "cancel") b.Files.Cancel(b.Files.Exchanges[0].Number);
        else if (how == "permission") b.Profiles.Update(a.Address, saved => saved!.WithSendsClipboard(false));
        else if (how == "switch") b.Files.SetOn(false);
        else a.Files.SetOn(false);

        await Until(() => Fails(() => ReadAll(stream)));
        Assert.True(b.Files.Exchanges[0].IsEnded);
        Assert.False(b.Files.Exchanges[0].HasFolder);
        Assert.Equal(how == "cancel", files.IsCurrent);
        if (how != "cancel") return;
        Assert.True(Fails(() => ReadAll(files.Open(0))));
        files.List();
        Assert.Equal(30_000_000, ReadAll(files.Open(0)).Length);
    }

    [Fact]
    public async Task Paths_that_windows_cannot_paste_are_refused()
    {
        var (a, b) = await CopyingAsync();
        var folder = Path.Combine(_root, "deep");
        Directory.CreateDirectory(Path.Combine(folder, new string('a', 130), new string('b', 130)));
        var files = await CopyAsync(a, b, folder);

        Assert.True(Fails(() => files.List()));

        Assert.Contains(b.Notices, notice => notice == new StatusMessage(MessageId.PasteTooLong, "A"));
    }

    [Fact]
    public async Task Files_that_were_deleted_after_copying_are_reported()
    {
        var (a, b) = await CopyingAsync();
        var file = a.Write("one.txt", 10);
        var files = await CopyAsync(a, b, file);
        File.Delete(file);

        Assert.True(Fails(() => files.List()));

        Assert.Contains(b.Notices, notice => notice == new StatusMessage(MessageId.CopyUnreadable, "A"));
        await Until(() => a.Notices.Contains(new StatusMessage(MessageId.OfferIncomplete, "B")));
    }

    [Fact]
    public async Task A_file_that_was_changed_after_the_list_was_read_is_reported_once()
    {
        var (a, b) = await CopyingAsync();
        var file = a.Write("one.bin", 20_000_000);
        var files = await CopyAsync(a, b, file);
        files.List();
        a.Write("one.bin", 20_000_001);

        Assert.True(Fails(() => ReadAll(files.Open(0))));

        await Task.Delay(200);
        Assert.Equal([new StatusMessage(MessageId.CopyUnreadable, "A")], b.Notices);
    }

    [Fact]
    public async Task Dropping_the_copies_ends_their_pastes()
    {
        var (a, b) = await CopyingAsync();
        var files = await CopyAsync(a, b, a.Write("one.bin", 30_000_000));
        files.List();
        using var stream = files.Open(0);
        stream.ReadExactly(new byte[1000]);

        b.Files.DropCopies();

        Assert.True(Fails(() => ReadAll(stream)));
        Assert.False(files.IsCurrent);
        Assert.Equal(FileExchangeState.Cancelled, b.Files.Exchanges[0].State);
        await Until(() => !a.Files.HasCopied);
    }

    private static bool Fails(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or FileReadException)
        {
            return true;
        }
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static bool Ended(Pc pc, int count) => pc.Files.Exchanges is var all && all.Count == count && all.All(info => info.IsEnded);

    private static async Task<string> StartBigAsync(Pc a, Pc b)
    {
        var file = a.Write("big.bin", 150_000_000);
        Assert.True(a.Files.Send(b.Address, [file]));
        await Until(() => b.Files.Exchanges.Count == 1 && b.Files.Exchanges[0].DoneBytes > 0);
        return file;
    }

    private async Task<(Pc A, Pc B)> SharingAsync(bool receives = true, bool sends = true)
    {
        var (a, b) = (Add("A"), Add("B"));
        a.Meet(b, receives, sends);
        b.Meet(a, true, true);
        await Until(() => a.Port.Devices.Count == 1 && b.Port.Devices.Count == 1);
        await Until(() => b.Files.Receivers.Count == 1 && (!receives || a.Files.Receivers.Count == 1));
        if (!sends) b.Profiles.Update(a.Address, saved => saved!.WithSendsFiles(false));
        return (a, b);
    }

    private Pc Add(string name)
    {
        var pc = new Pc(Path.Combine(_root, name), name);
        _pcs.Add(pc);
        return pc;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var tries = 0; tries < 2000; tries++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }
        Assert.Fail("The condition was not met within 20 s.");
    }

    private sealed class Pc : IDisposable
    {
        private readonly string _root;
        private readonly string _name;
        private readonly PcIdentity _identity;
        private readonly string _keyName = $"LazyControl.Tests.{Guid.NewGuid():N}";
        private int _port;

        public Pc(string root, string name)
        {
            _root = root;
            _name = name;
            Directory.CreateDirectory(root);
            _identity = PcIdentity.Open(Path.Combine(root, "pc.cer"), _keyName);
            Profiles = new(Path.Combine(root, "devices.json"));
            Start();
        }

        public string Folder => Path.Combine(_root, "received");
        public string Address => DeviceProfile.PcAddress(_identity.Id);
        public DeviceProfileStore Profiles { get; }
        public PcPort Port { get; private set; } = null!;
        public PcNetwork Network { get; private set; } = null!;
        public FileSharing Files { get; private set; } = null!;
        public System.Collections.Concurrent.ConcurrentQueue<RemoteFiles> Copies { get; } = new();
        public TaskCompletionSource<FileOfferMessage> LastOffer { get; } = new();
        public System.Collections.Concurrent.ConcurrentQueue<StatusMessage> Notices { get; } = new();

        public void Meet(Pc other, bool receives, bool sends) => Profiles.Save(new DeviceProfile(other.Address, other._name)
        {
            Approved = true, Host = $"127.0.0.1:{other._port}", ReceivesFiles = receives, SendsFiles = sends
        });

        public void StartNetwork()
        {
            Network = new(_identity, _name, Profiles, new()
            {
                Bind = IPAddress.Loopback, Port = _port, Discover = false, SecondDialMs = 300, RetryMs = 300, FilesRetryMs = 200
            });
            _port = Network.Port;
            Port.Use(Network);
            Network.Start();
        }

        public void Restart()
        {
            Stop();
            Start();
        }

        public string Write(string name, int size)
        {
            var path = Path.Combine(_root, name);
            File.WriteAllBytes(path, RandomNumberGenerator.GetBytes(size));
            return path;
        }

        public void Dispose()
        {
            Stop();
            _identity.Dispose();
            CngKey.Open(_keyName).Delete();
        }

        private void Start()
        {
            Port = new();
            Files = new(Port, Profiles, () => Folder);
            Files.Notice += Notices.Enqueue;
            Port.Received += (_, message) =>
            {
                if (message.Type == PcMessageType.Offer) LastOffer.TrySetResult(message.AsOffer);
            };
            Files.SetOn(true);
            StartNetwork();
        }

        private void Stop()
        {
            Network.Dispose();
            Files.Dispose();
        }
    }
}
