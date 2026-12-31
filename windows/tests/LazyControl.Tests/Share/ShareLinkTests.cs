using LazyControl.Core;

namespace LazyControl.Tests.Share;

public sealed class ShareLinkTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"share-{Guid.NewGuid():N}")).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void TheSecretHas256BitsAndIsNewEachTime()
    {
        var secrets = Enumerable.Range(0, 50).Select(_ => new ShareLink(ShareContent.OfText("a")).Secret).ToList();
        Assert.Equal(50, secrets.Distinct().Count());
        Assert.All(secrets, secret => Assert.Matches("^[A-Za-z0-9_-]{43}$", secret));
        Assert.All(secrets, secret => Assert.Equal(32, System.Buffers.Text.Base64Url.DecodeFromChars(secret).Length));
    }

    [Fact]
    public void OnlyThePageAndTheChosenFilesAreFound()
    {
        var link = new ShareLink(ShareContent.OfFiles([File("a.txt", "one"), File("b.txt", "three")]));
        var secret = link.Secret;
        Assert.True(link.Find($"/{secret}")!.IsPage);
        Assert.Equal("a.txt", link.Find($"/{secret}/0")!.File!.Name);
        Assert.Equal("b.txt", link.Find($"/{secret}/1")!.File!.Name);
        foreach (var target in new[]
        {
            "", "/", "//", $"/{secret}/", $"/{secret}/2", $"/{secret}/-1", $"/{secret}/00", $"/{secret}/+0", $"/{secret}/0/", $"/{secret}/a.txt", $"/{secret}/0?x",
            $"/{secret}?x", $"/{secret}/..", $"/{secret}/%30", $"/{secret}/../0", $"/{secret[..42]}", $"/{secret}A", $"/{secret.ToLowerInvariant()}!", "/favicon.ico",
            $"/{new string('A', 43)}", $"/{new string('A', 43)}/0", $"{secret}/0", $"/{(secret[0] == 'A' ? 'B' : 'A')}{secret[1..]}/0"
        }) Assert.Null(link.Find(target));
    }

    [Fact]
    public void ATextHasNoFiles()
    {
        var link = new ShareLink(ShareContent.OfText("words"));
        Assert.True(link.Find($"/{link.Secret}")!.IsPage);
        Assert.Null(link.Find($"/{link.Secret}/0"));
    }

    [Fact]
    public void FilesThatCannotBeReadAreCounted()
    {
        var used = File("used.txt", "x");
        using var lockIt = new FileStream(used, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var content = ShareContent.OfFiles([File("a.txt", "one"), _folder, Path.Combine(_folder, "gone.txt"), "a.txt", used, "C:\\a\0b"]);
        Assert.Equal("a.txt", Assert.Single(content.Files).Name);
        Assert.Equal(3, content.Files[0].Size);
        Assert.Equal(5, content.LeftOut);
    }

    [Fact]
    public void NothingPrivateIsPrinted()
    {
        var content = ShareContent.OfFiles([File("private-name.txt", "one")]);
        var link = new ShareLink(content);
        Assert.DoesNotContain("private", $"{content} {content.Files[0]} {link} {link.Find($"/{link.Secret}/0")}");
        Assert.DoesNotContain(link.Secret, $"{link} {new ShareRequest("GET", $"/{link.Secret}", "a", null, null)}");
        Assert.DoesNotContain("words", $"{ShareContent.OfText("words")}");
    }

    private string File(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }
}
