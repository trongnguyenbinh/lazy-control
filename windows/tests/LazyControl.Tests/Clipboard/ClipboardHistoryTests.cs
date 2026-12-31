using System.Buffers.Binary;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Clipboard;

public sealed class ClipboardHistoryTests
{
    private const int EightHours = 28_800;
    private readonly ManualClock _clock = new();
    private readonly ClipboardHistory _history;
    private int _changes;

    public ClipboardHistoryTests()
    {
        _history = new(_clock);
        _history.Changed += () => _changes++;
    }

    [Fact]
    public void ListsTheNewestFirstWithTimeAndSource()
    {
        Add("one");
        _clock.Advance(60);
        Add("two", "Desk");
        var entries = _history.Find("");
        Assert.Equal(["two", "one"], entries.Select(entry => entry.Content.Text));
        Assert.Equal(["Desk", null], entries.Select(entry => entry.Source));
        Assert.Equal(new DateTimeOffset(1970, 1, 1, 0, 1, 0, TimeSpan.Zero), entries[0].Time);
        Assert.Equal(new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero), entries[1].Time);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void TheSameContentMovesToTheTop()
    {
        Add("one", "Desk");
        Add("two");
        var id = _history.Find("one").Single().Id;
        _clock.Advance(5);
        Add("one", "Laptop");
        var entries = _history.Find("");
        Assert.Equal(["one", "two"], entries.Select(entry => entry.Content.Text));
        Assert.Equal((id, "Laptop"), (entries[0].Id, entries[0].Source));
        Assert.Equal(new DateTimeOffset(1970, 1, 1, 0, 0, 5, TimeSpan.Zero), entries[0].Time);
        Assert.Equal(3, _changes);
    }

    [Fact]
    public void TheSamePictureIsListedOnceAndAnotherOneIsNot()
    {
        _history.Add(Picture(100, 1), null);
        _history.Add(Picture(100, 1), null);
        _history.Add(Picture(100, 2), null);
        Assert.Equal(2, _history.Find("").Count);
    }

    [Fact]
    public void ContentThatIsTooLargeIsLeftOut()
    {
        Add(new string('x', 1_048_577));
        _history.Add(Picture(10_485_761, 1), null);
        Assert.Empty(_history.Find(""));
        Assert.Equal(0, _changes);
        Add(new string('x', 1_048_576));
        Assert.Single(_history.Find(""));
    }

    [Fact]
    public void SearchFindsTextsInAnyCaseAndNoPictures()
    {
        Add("Hello World");
        Add("Đường về nhà");
        _history.Add(Picture(100, 1), "Hello");
        Assert.Equal(["Hello World"], _history.Find("WORLD").Select(entry => entry.Content.Text));
        Assert.Equal(["Đường về nhà"], _history.Find("đƯỜNG").Select(entry => entry.Content.Text));
        Assert.Empty(_history.Find("Picture"));
        Assert.Equal(3, _history.Find("").Count);
    }

    [Fact]
    public void GivesAndRemovesOneEntry()
    {
        Add("one");
        Add("two");
        var id = _history.Find("one").Single().Id;
        Assert.Equal("one", _history.Get(id)!.Text);
        Assert.Null(_history.Get("unknown"));
        _history.Remove("unknown");
        Assert.Equal(2, _changes);
        _history.Remove(id);
        Assert.Null(_history.Get(id));
        Assert.Equal(["two"], _history.Find("").Select(entry => entry.Content.Text));
        Assert.Equal(3, _changes);
    }

    [Fact]
    public void ClearingWhatWasShownKeepsTheListWhenSomethingNewerArrived()
    {
        Assert.False(_history.Clear("nothing"));
        Add("one");
        Add("two");
        var shown = _history.Find("")[0].Id;
        Add("three");
        Assert.False(_history.Clear(shown));
        Assert.Equal(["three", "two", "one"], _history.Find("").Select(entry => entry.Content.Text));
        Assert.Equal(3, _changes);
        Assert.True(_history.Clear(_history.Find("")[0].Id));
        Assert.Empty(_history.Find(""));
        Assert.Equal(4, _changes);
    }

    [Fact]
    public void ClearEmptiesTheListAndTellsItOnce()
    {
        _history.Clear();
        Assert.Equal(0, _changes);
        Add("one");
        _history.Clear();
        _history.Clear();
        Assert.Empty(_history.Find(""));
        Assert.Null(_history.NextExpiry);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void EntriesEndAfterEightHours()
    {
        Assert.Null(_history.NextExpiry);
        Add("one");
        var id = _history.Find("").Single().Id;
        _clock.Advance(3600);
        Add("two");
        Assert.Equal(new DateTimeOffset(1970, 1, 1, 8, 0, 0, TimeSpan.Zero), _history.NextExpiry);
        _clock.Advance(EightHours - 3601);
        _history.RemoveExpired();
        Assert.Equal(2, _history.Find("").Count);
        Assert.Equal(2, _changes);
        _clock.Advance(1);
        Assert.Null(_history.Get(id));
        Assert.Equal(["two"], _history.Find("").Select(entry => entry.Content.Text));
        Assert.Equal(new DateTimeOffset(1970, 1, 1, 8, 0, 0, TimeSpan.Zero), _history.NextExpiry);
        _history.RemoveExpired();
        _history.RemoveExpired();
        Assert.Equal(3, _changes);
        Assert.Equal(new DateTimeOffset(1970, 1, 1, 9, 0, 0, TimeSpan.Zero), _history.NextExpiry);
    }

    [Fact]
    public void CopyingAgainStartsTheEightHoursAgain()
    {
        Add("one");
        _clock.Advance(3600);
        Add("one");
        Assert.Equal(new DateTimeOffset(1970, 1, 1, 9, 0, 0, TimeSpan.Zero), _history.NextExpiry);
    }

    [Fact]
    public void KeepsOneHundredEntries()
    {
        for (var number = 1; number <= 101; number++) Add($"text {number}");
        var entries = _history.Find("");
        Assert.Equal(100, entries.Count);
        Assert.Equal(("text 101", "text 2"), (entries[0].Content.Text, entries[99].Content.Text));
    }

    [Fact]
    public void KeepsSixtyFourMegabytes()
    {
        for (byte number = 1; number <= 8; number++) _history.Add(Picture(8_388_608, number), null);
        Assert.Equal(8, _history.Find("").Count);
        Add("x");
        var entries = _history.Find("");
        Assert.Equal(8, entries.Count);
        Assert.Equal(2, entries[^1].Content.Bytes[^1]);
        Assert.Equal("x", entries[0].Content.Text);
    }

    [Fact]
    public void AnEntryDoesNotShowItsContentAndItsIdIsNotMadeFromIt()
    {
        Add("secret");
        var first = _history.Find("").Single();
        Assert.DoesNotContain("secret", first.ToString());
        var other = new ClipboardHistory(_clock);
        other.Add(ClipboardContent.OfText("secret")!, null);
        Assert.NotEqual(first.Id, other.Find("").Single().Id);
    }

    [Fact]
    public async Task ChangedIsRaisedOutsideTheLock()
    {
        var counts = new List<int>();
        _history.Changed += () => counts.Add(Task.Run(() => _history.Find("").Count).WaitAsync(Limits.Wait).GetAwaiter().GetResult());
        await Task.Run(() =>
        {
            Add("one");
            _history.Remove(_history.Find("").Single().Id);
            Add("two");
            _clock.Advance(EightHours);
            _history.RemoveExpired();
            Add("three");
            _history.Clear();
        }).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal([1, 0, 1, 0, 1, 0], counts);
    }

    [Fact]
    public void ManyThreadsCanUseItAtOnce()
    {
        var history = new ClipboardHistory(TimeProvider.System);
        Parallel.For(0, 2000, number =>
        {
            history.Add(ClipboardContent.OfText($"text {number % 150}")!, null);
            foreach (var entry in history.Find("1")) if (number % 7 == 0) history.Remove(entry.Id);
            history.RemoveExpired();
        });
        var entries = history.Find("");
        Assert.InRange(entries.Count, 1, 100);
        Assert.Equal(entries.Count, entries.Select(entry => entry.Content.Text).Distinct().Count());
    }

    [Fact]
    public void ReceivedContentIsMarkedEvenWithoutAName()
    {
        var content = ClipboardContent.OfText("one")!;
        _history.Add(content, null, isReceived: true);
        Assert.True(_history.Find("")[0].IsReceived);
        _history.Add(content, null);
        Assert.False(Assert.Single(_history.Find("")).IsReceived);
    }

    private void Add(string text, string? source = null) => _history.Add(ClipboardContent.OfText(text)!, source);

    private static ClipboardContent Picture(int size, byte mark)
    {
        var png = new byte[size];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 }.CopyTo(png, 0);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), 10);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), 10);
        png[^1] = mark;
        return ClipboardContent.OfPicture(png)!;
    }
}
