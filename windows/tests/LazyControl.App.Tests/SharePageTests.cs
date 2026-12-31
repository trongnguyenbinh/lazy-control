using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class SharePageTests : IDisposable
{
    private readonly ManualClock _clock = new();
    private readonly List<JsonElement> _posts = [];
    private readonly QuickShare _share;
    private readonly SharePage _page;
    private IReadOnlyList<string> _chosen = [];

    public SharePageTests()
    {
        _share = new(() => Texts.For("en"), () => [new("127.0.0.1", "Test", true)], _clock);
        _page = new(_share, () => _chosen, action => { lock (_posts) action(); }, json => { lock (_posts) _posts.Add(JsonDocument.Parse(json).RootElement); });
    }

    public void Dispose()
    {
        _page.Dispose();
        _share.Dispose();
    }

    [Theory]
    [InlineData("""{"action":"shareFiles"}""", ShareAction.Files)]
    [InlineData("""{"action":"shareText","text":""}""", ShareAction.Text)]
    [InlineData("""{"action":"chooseNetwork","address":"10.0.0.1"}""", ShareAction.Choose)]
    [InlineData("""{"action":"stopSharing"}""", ShareAction.Stop)]
    public void ReadsKnownCommands(string json, ShareAction action) => Assert.Equal(action, ShareCommand.Parse(json)?.Action);

    [Theory]
    [InlineData("""{"action":"shareText"}""")]
    [InlineData("""{"action":"shareText","text":5}""")]
    [InlineData("""{"action":"chooseNetwork"}""")]
    [InlineData("""{"action":"chooseNetwork","address":""}""")]
    [InlineData("""{"action":"files"}""")]
    [InlineData("null")]
    [InlineData("[")]
    public void RefusesOtherCommands(string json) => Assert.Null(ShareCommand.Parse(json));

    [Fact]
    public void ACommandDoesNotPrintTheText() => Assert.DoesNotContain("words", $"{new ShareCommand(ShareAction.Text, "words")}");

    [Fact]
    public void ATextIsSharedStoppedAndEnds()
    {
        _page.Show();
        Assert.False(_posts[0].GetProperty("isActive").GetBoolean());
        _page.Handle(new(ShareAction.Text, "secret words"));
        var open = Wait(post => post.GetProperty("isActive").GetBoolean());
        Assert.Equal("share", open.GetProperty("type").GetString());
        Assert.Equal(12, open.GetProperty("textLength").GetInt32());
        Assert.DoesNotContain("secret words", open.GetRawText());
        Assert.StartsWith("http://127.0.0.1:", open.GetProperty("link").GetString());
        Assert.Equal(37, open.GetProperty("code").GetArrayLength());
        Assert.Equal(DateTimeOffset.UnixEpoch.AddMinutes(10), open.GetProperty("endsAt").GetDateTimeOffset());
        _page.Handle(new(ShareAction.Stop));
        Assert.False(Last().GetProperty("isActive").GetBoolean());
        Assert.False(Last().GetProperty("hasExpired").GetBoolean());

        _page.Handle(new(ShareAction.Text, "again"));
        Wait(post => post.GetProperty("isActive").GetBoolean());
        _clock.Advance(600);
        var ended = Wait(post => post.GetProperty("hasExpired").GetBoolean() && !post.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, ended.GetProperty("link").ValueKind);
        Assert.Equal(0, ended.GetProperty("code").GetArrayLength());
    }

    [Fact]
    public void ChosenFilesAreListedAndACancelledDialogChangesNothing()
    {
        _page.Handle(new(ShareAction.Files));
        Thread.Sleep(100);
        Assert.Empty(_posts);
        var file = Path.Combine(AppContext.BaseDirectory, "LazyControl.AppTests.share.txt");
        File.WriteAllText(file, "12345");
        _chosen = [file, file + ".gone"];
        _page.Handle(new(ShareAction.Files));
        var open = Wait(post => post.GetProperty("isActive").GetBoolean());
        Assert.Equal("LazyControl.AppTests.share.txt", open.GetProperty("files")[0].GetProperty("name").GetString());
        Assert.Equal(5, open.GetProperty("files")[0].GetProperty("size").GetInt64());
        Assert.Equal(1, open.GetProperty("leftOut").GetInt32());
        Assert.DoesNotContain("BaseDirectory", open.GetRawText());
        Assert.DoesNotContain(@":\\", open.GetRawText());
    }

    [Theory]
    [InlineData("", "share.problem.NoText", null)]
    [InlineData("long", "share.problem.TextTooLong", 100_000)]
    public void AProblemNamesItsTextAndLimit(string text, string key, int? limit)
    {
        _page.Handle(new(ShareAction.Text, text == "long" ? new('a', 100_001) : text));
        var problem = Wait(post => post.GetProperty("problem").ValueKind == JsonValueKind.Object).GetProperty("problem");
        Assert.Equal(key, problem.GetProperty("key").GetString());
        Assert.Equal(limit, problem.GetProperty("limit").Deserialize<int?>());
    }

    [Theory]
    [InlineData(100_000, true)]
    [InlineData(100_001, false)]
    [InlineData(3_000_000, false)]
    public void ALongTextFromThePageIsNeverCutSilently(int length, bool isShared)
    {
        _page.Handle(ShareCommand.Parse(JsonSerializer.Serialize(new { action = "shareText", text = new string('\u1ec7', length) }))!);
        var post = Wait(post => post.GetProperty("isActive").GetBoolean() || post.GetProperty("problem").ValueKind == JsonValueKind.Object);
        Assert.Equal(isShared, post.GetProperty("isActive").GetBoolean());
        Assert.Equal(100_000, post.GetProperty("maxText").GetInt32());
        if (!isShared) Assert.Equal("share.problem.TextTooLong", post.GetProperty("problem").GetProperty("key").GetString());
    }

    [Fact]
    public void EveryProblemHasATextInBothLanguages()
    {
        foreach (var language in Texts.Languages)
            foreach (var problem in Enum.GetValues<ShareProblem>()) Assert.NotEmpty(Texts.For(language)[$"share.problem.{problem}"]);
    }

    [Fact]
    public async Task TheAppSharesOnlyWhileALinkIsOpenAndStopsWithIt()
    {
        var name = $"T{Guid.NewGuid():N}"[..20];
        var posts = new List<JsonElement>();
        var host = new AppHost(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", name]));
        try
        {
            using var bridge = new UiBridge(host, json => posts.Add(JsonDocument.Parse(json).RootElement), _ => { }, _ => { });
            UiThread.Receive(bridge, """{"action":"ready"}""");
            Assert.False(posts.Last(IsShare).GetProperty("isActive").GetBoolean());
            Assert.Null(host.Share.View.Link);
            UiThread.Receive(bridge, """{"action":"shareText","text":"abc"}""");
            Assert.True(UiThread.Until(() => host.Share.View.Link is not null, 5000));
            for (var turn = 0; turn < 100 && posts.Last(IsShare).GetProperty("link").GetString() is null; turn++)
            {
                Thread.Sleep(20);
                UiThread.Pump();
            }
            var link = posts.Last(IsShare).GetProperty("link").GetString()!;
            Assert.StartsWith("http://127.0.0.1:", link);
            using var client = new HttpClient();
            Assert.Contains("abc", await Task.Run(() => client.GetStringAsync(link)));
            host.Share.Dispose();
            await Assert.ThrowsAnyAsync<HttpRequestException>(() => Task.Run(() => client.GetStringAsync(link)));
        }
        finally
        {
            host.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{name}", throwOnMissingSubKey: false);
            if (Directory.Exists(host.Instance.DataFolder)) Directory.Delete(host.Instance.DataFolder, recursive: true);
        }

        static bool IsShare(JsonElement post) => post.GetProperty("type").GetString() == "share";
    }

    private JsonElement Last()
    {
        lock (_posts) return _posts[^1];
    }

    private JsonElement Wait(Func<JsonElement, bool> isWanted)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            lock (_posts)
                if (_posts.Count > 0 && isWanted(_posts[^1])) return _posts[^1];
            Assert.True(watch.ElapsedMilliseconds < 5000, "The page was not told.");
            Thread.Sleep(10);
        }
    }
}
