using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.AppTests;

public sealed class ClipboardTests
{
    private readonly ManualClock _clock = new();
    private readonly List<JsonElement> _posts = [];
    private readonly List<string> _copied = [];
    private readonly ClipboardHistory _history;
    private readonly ClipboardPage _page;
    private bool _isKept = true;
    private int _previewed;

    public ClipboardTests()
    {
        _history = new(_clock);
        _page = new(_history, () => _isKept, isKept => _isKept = isKept, (id, copied) => { _copied.Add(id); copied(); },
            png => { Interlocked.Increment(ref _previewed); return png; }, json => { lock (_posts) _posts.Add(JsonDocument.Parse(json).RootElement); });
    }

    [Theory]
    [InlineData("""{"action":"clipboardPage","enabled":true}""", ClipboardAction.Open)]
    [InlineData("""{"action":"keepClipboard","enabled":false}""", ClipboardAction.Keep)]
    [InlineData("""{"action":"searchClipboard","search":""}""", ClipboardAction.Search)]
    [InlineData("""{"action":"copyClipboard","id":"a"}""", ClipboardAction.Copy)]
    [InlineData("""{"action":"removeClipboard","id":"a"}""", ClipboardAction.Remove)]
    [InlineData("""{"action":"clearClipboard","id":"a"}""", ClipboardAction.Clear)]
    public void ReadsKnownCommands(string json, ClipboardAction action) => Assert.Equal(action, ClipboardCommand.Parse(json)?.Action);

    [Theory]
    [InlineData("""{"action":"keepClipboard"}""")]
    [InlineData("""{"action":"keepClipboard","enabled":"yes"}""")]
    [InlineData("""{"action":"searchClipboard"}""")]
    [InlineData("""{"action":"copyClipboard"}""")]
    [InlineData("""{"action":"copyClipboard","id":""}""")]
    [InlineData("""{"action":"removeClipboard","id":5}""")]
    [InlineData("""{"action":"clearClipboard"}""")]
    [InlineData("""{"action":"clearClipboard","id":""}""")]
    [InlineData("""{"action":"files","enabled":true}""")]
    [InlineData("null")]
    [InlineData("[")]
    public void RefusesOtherCommands(string json) => Assert.Null(ClipboardCommand.Parse(json));

    [Fact]
    public void SearchHasAtMost200Characters()
    {
        Assert.NotNull(ClipboardCommand.Parse($$"""{"action":"searchClipboard","search":"{{new string('a', 200)}}"}"""));
        Assert.Null(ClipboardCommand.Parse($$"""{"action":"searchClipboard","search":"{{new string('a', 201)}}"}"""));
    }

    [Fact]
    public void NothingIsPostedWhileThePageIsClosed()
    {
        Add("one");
        Do(ClipboardAction.Clear, text: _history.Find("")[0].Id);
        Thread.Sleep(100);
        Assert.Empty(_posts);
    }

    [Fact]
    public void ListsNewestFirstAndSearches()
    {
        Add("first");
        _history.Add(ClipboardContent.OfText("Second")!, "LAPTOP");
        Do(ClipboardAction.Open, true);
        var list = Wait(json => Texts(json).Count == 2);
        Assert.Equal(["Second", "first"], Texts(list));
        Assert.Equal("LAPTOP", list.GetProperty("entries")[0].GetProperty("source").GetString());
        Do(ClipboardAction.Search, text: "sec");
        Assert.Equal(["Second"], Texts(Wait(json => Texts(json).Count == 1)));
        Do(ClipboardAction.Search, text: "none");
        Assert.True(Wait(json => Texts(json).Count == 0).GetProperty("hasEntries").GetBoolean());
    }

    [Fact]
    public void ClearAllLeavesWhatArrivedAfterTheQuestion()
    {
        Do(ClipboardAction.Open, true);
        Assert.Equal(JsonValueKind.Null, Wait(json => Texts(json).Count == 0).GetProperty("newest").ValueKind);
        Add("Old");
        Add("shown");
        Do(ClipboardAction.Search, text: "old");
        var shown = _history.Find("shown")[0].Id;
        var asked = Wait(json => Texts(json).SequenceEqual(["Old"]) && json.GetProperty("newest").GetString() == shown).GetProperty("newest").GetString()!;
        Add("later");
        Do(ClipboardAction.Clear, text: asked);
        Assert.Equal(3, _history.Find("").Count);
        lock (_posts) Assert.DoesNotContain(_posts, json => json.GetProperty("type").GetString() == "clipboardDone");
        Do(ClipboardAction.Clear, text: _history.Find("later")[0].Id);
        Assert.Empty(_history.Find(""));
        lock (_posts) Assert.Contains(_posts, json => json.GetProperty("type").GetString() == "clipboardDone");
    }

    [Fact]
    public void AnUnknownIdentifierDoesNothing()
    {
        Add("one");
        Do(ClipboardAction.Open, true);
        Wait(json => Texts(json).Count == 1);
        Do(ClipboardAction.Copy, text: "other");
        Do(ClipboardAction.Remove, text: "other");
        Assert.Empty(_copied);
        Assert.Single(_history.Find(""));
        lock (_posts) Assert.DoesNotContain(_posts, IsDone);
    }

    [Fact]
    public void CopyAndRemoveAreConfirmed()
    {
        Add("one");
        var id = _history.Find("")[0].Id;
        Do(ClipboardAction.Open, true);
        Do(ClipboardAction.Copy, text: id);
        Do(ClipboardAction.Remove, text: id);
        Assert.Equal([id], _copied);
        Assert.Empty(_history.Find(""));
        lock (_posts) Assert.Equal(["copied", "removed"], _posts.Where(IsDone).Select(json => json.GetProperty("done").GetString()));
    }

    [Fact]
    public void AnExpiredEntryIsNotCopied()
    {
        Add("one");
        var id = _history.Find("")[0].Id;
        _clock.Advance(8 * 3600);
        Do(ClipboardAction.Copy, text: id);
        Assert.Empty(_copied);
    }

    [Theory]
    [InlineData(ClipboardAction.Copy)]
    [InlineData(ClipboardAction.Remove)]
    public void AnExpiredEntryLeavesTheOpenPageWhenItIsUsed(ClipboardAction action)
    {
        Add("one");
        var id = _history.Find("")[0].Id;
        Do(ClipboardAction.Open, true);
        Wait(json => Texts(json).Count == 1);
        _clock.Advance(8 * 3600);
        Do(action, text: id);
        Wait(json => Texts(json).Count == 0);
        Assert.Null(_history.NextExpiry);
        lock (_posts) Assert.DoesNotContain(_posts, IsDone);
    }

    [Fact]
    public void APageThatOpensAgainHasNoSearch()
    {
        Add("one");
        Add("two");
        Do(ClipboardAction.Open, true);
        Do(ClipboardAction.Search, text: "one");
        Wait(json => Texts(json).Count == 1);
        Do(ClipboardAction.Open);
        Do(ClipboardAction.Open, true);
        Assert.Equal(["two", "one"], Texts(Wait(json => Texts(json).Count == 2)));
    }

    [Fact]
    public void ThePreviewOfARemovedEntryIsDropped()
    {
        _history.Add(ClipboardContent.OfPicture(Png(2, 2))!, null);
        Add("text");
        Do(ClipboardAction.Open, true);
        WaitUntil(() => Previews() == 1);
        var previews = (Dictionary<string, string?>)typeof(ClipboardPage)
            .GetField("_previews", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_page)!;
        Assert.Single(previews);
        Do(ClipboardAction.Remove, text: _history.Find("")[1].Id);
        Wait(json => Texts(json).Count == 1);
        Assert.Empty(previews);
    }

    [Fact]
    public void ThePageIsDrawnAgainAfterAFailure()
    {
        var calls = 0;
        using var page = new ClipboardPage(_history, () => Interlocked.Increment(ref calls) > 1 ? true : throw new IOException(), _ => { }, (_, _) => { },
            _ => null, json => { lock (_posts) _posts.Add(JsonDocument.Parse(json).RootElement); });
        page.Handle(new(ClipboardAction.Open, true));
        WaitUntil(() => Volatile.Read(ref calls) == 1);
        Thread.Sleep(100);
        page.Handle(new(ClipboardAction.Search));
        WaitUntil(() => Lists() == 1);
    }

    [Fact]
    public void APreviewIsMadeOnceAndShownAgainAfterASearch()
    {
        _history.Add(ClipboardContent.OfPicture(Png(2, 2))!, null);
        Do(ClipboardAction.Open, true);
        WaitUntil(() => Previews() == 1);
        Add("text");
        Wait(json => Texts(json).Count == 2);
        Assert.Equal(1, Previews());
        Do(ClipboardAction.Search, text: "text");
        Wait(json => Texts(json).Count == 1);
        Do(ClipboardAction.Search);
        WaitUntil(() => Previews() == 2);
        Assert.Equal(1, _previewed);
    }

    [Fact]
    public void APageThatOpensAgainGetsEverythingAgain()
    {
        _history.Add(ClipboardContent.OfPicture(Png(2, 2))!, null);
        Do(ClipboardAction.Open, true);
        WaitUntil(() => Previews() == 1);
        Do(ClipboardAction.Open, true);
        WaitUntil(() => Lists() == 2 && Previews() == 2);
    }

    [Fact]
    public void TheSwitchIsShownAgainWhenItCannotBeSaved()
    {
        using var page = new ClipboardPage(_history, () => false, _ => throw new IOException(), (_, _) => { }, _ => null,
            json => { lock (_posts) _posts.Add(JsonDocument.Parse(json).RootElement); });
        page.Handle(new(ClipboardAction.Open, true));
        WaitUntil(() => Lists() == 1);
        Assert.Throws<IOException>(() => page.Handle(new(ClipboardAction.Keep, true)));
        WaitUntil(() => Lists() == 2);
    }

    [Fact]
    public void ATextIsCutTo300CharactersWithoutSplittingOne()
    {
        Assert.Equal((300, false), Cut(new string('a', 300)));
        Assert.Equal((300, true), Cut(new string('a', 301)));
        Assert.Equal((299, true), Cut(new string('a', 299) + "\U0001F600b"));
        Assert.Equal((1, false), Cut("\r\n a \t"));
        Assert.Equal((0, false), Cut(" \n"));

        static (int, bool) Cut(string text)
        {
            var kept = UiKept.From(new("id", ClipboardContent.OfText(text)!, default, null));
            return (kept.Text!.Length, kept.IsCut);
        }
    }

    [Fact]
    public void EntriesExpireByThemselves()
    {
        using var expiry = new HistoryExpiry(_history, _clock);
        var changes = 0;
        Add("one");
        _clock.Advance(3600);
        Add("two");
        _history.Changed += () => changes++;
        _clock.Advance(7 * 3600 - 1);
        Assert.Equal(0, changes);
        _clock.Advance(2);
        Assert.Equal(1, changes);
        _clock.Advance(3600);
        Assert.Equal(2, changes);
        Assert.Null(_history.NextExpiry);
    }

    [Theory]
    [InlineData(1600, 800, 320, 160)]
    [InlineData(400, 1600, 80, 320)]
    [InlineData(100, 50, 100, 50)]
    public void APreviewHasSidesOfAtMost320Pixels(int width, int height, int shownWidth, int shownHeight)
    {
        var frame = BitmapFrame.Create(new MemoryStream(PicturePreview.Of(Png(width, height))!));
        Assert.Equal((shownWidth, shownHeight), (frame.PixelWidth, frame.PixelHeight));
    }

    [Fact]
    public void ADamagedPictureHasNoPreview() => Assert.Null(PicturePreview.Of(Png(500, 500)[..60]));

    private static bool IsDone(JsonElement json) => json.GetProperty("type").GetString() == "clipboardDone";

    private static List<string?> Texts(JsonElement json) =>
        json.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("text").GetString()).ToList();

    private int Previews() { lock (_posts) return _posts.Count(json => json.GetProperty("type").GetString() == "clipboardPreview"); }

    private int Lists() { lock (_posts) return _posts.Count(json => json.GetProperty("type").GetString() == "clipboard"); }

    private void Add(string text) => _history.Add(ClipboardContent.OfText(text)!, null);

    private void Do(ClipboardAction action, bool enabled = false, string text = "") => _page.Handle(new(action, enabled, text));

    private JsonElement Wait(Predicate<JsonElement> isWanted)
    {
        JsonElement found = default;
        WaitUntil(() =>
        {
            lock (_posts) found = _posts.LastOrDefault(json => json.GetProperty("type").GetString() == "clipboard");
            return found.ValueKind == JsonValueKind.Object && isWanted(found);
        });
        return found;
    }

    private static void WaitUntil(Func<bool> isDone) => Assert.True(SpinWait.SpinUntil(isDone, 3000));

    private static byte[] Png(int width, int height)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, new byte[width * 3 * height], width * 3)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
