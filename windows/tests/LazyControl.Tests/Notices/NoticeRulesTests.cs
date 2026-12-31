using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Notices;

public sealed class NoticeRulesTests : IDisposable
{
    private readonly TestFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void OnlyChangedAppsAreStored()
    {
        var rules = Rules();
        Assert.Equal((false, ShowRule.Show), (rules.Hides("chat", "Chat"), rules.RuleFor("chat")));
        rules.SetHidden("chat", "Chat", true);
        rules.SetRule("mail", "Mail", ShowRule.ListOnly);
        var saved = Rules();
        Assert.Equal((true, false), (saved.Hides("chat", "Chat"), saved.Hides("mail", "Mail")));
        Assert.Equal((ShowRule.Show, ShowRule.ListOnly), (saved.RuleFor("chat"), saved.RuleFor("mail")));
        Assert.Equal([new("chat", "Chat")], saved.Hidden);
        Assert.Equal([new("mail", "Mail")], saved.Ruled);
        saved.SetHidden("chat", "Chat", false);
        saved.SetRule("mail", "Mail", ShowRule.Show);
        Assert.Equal((0, 0), (Rules().Hidden.Count, Rules().Ruled.Count));
    }

    [Fact]
    public void AChangeIsTold()
    {
        var rules = Rules();
        var changes = 0;
        rules.Changed += () => changes++;
        rules.SetHidden("chat", "Chat", true);
        rules.SetHidden("chat", "Chat", true);
        rules.SetRule("chat", "Chat", ShowRule.Hide);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void AHiddenAppIsFoundByItsNameToo()
    {
        var rules = Rules();
        rules.SetHidden("Example.Music_1!App", "Music", true);
        Assert.True(rules.Hides("music.exe", "MUSIC"));
        Assert.False(rules.Hides("video.exe", "Video"));
    }

    [Theory]
    [InlineData("no json")]
    [InlineData("null")]
    [InlineData("""{"hidden":[{"id":"","name":"Chat"}],"ruled":[]}""")]
    [InlineData("""{"hidden":[{"id":"chat"}],"ruled":[]}""")]
    [InlineData("""{"hidden":[null],"ruled":[]}""")]
    [InlineData("""{"hidden":[]}""")]
    [InlineData("""{"hidden":[],"ruled":[{"id":"chat","name":"Chat","rule":7}]}""")]
    [InlineData("""{"hidden":[],"ruled":[{"id":"chat","name":"Chat","rule":"Loud"}]}""")]
    public void ADamagedFileIsKeptAndHidesEverythingUntilTheUserSaysSo(string content)
    {
        File.WriteAllText(PathOf(), content);
        var rules = Rules();
        Assert.True(rules.IsDamaged);
        Assert.True(rules.Hides("anything", "Any"));
        Assert.Equal(content, File.ReadAllText(PathOf() + ".bad"));
        rules.SetHidden("chat", "Chat", true);
        Assert.True(rules.Hides("anything", "Any"));
        rules.Reset();
        Assert.Equal((false, false), (rules.IsDamaged, rules.Hides("anything", "Any")));
        Assert.False(Rules().IsDamaged);
    }

    [Fact]
    public void AnAppThatSentALongNameIsStoredWithoutControlCharacters()
    {
        var rules = Rules();
        rules.SetRule("chat", "Ch\u0007at", ShowRule.Hide);
        Assert.Equal("Chat", rules.Ruled.Single().Name);
        rules.SetRule("", "Nothing", ShowRule.Hide);
        rules.SetRule(new string('a', 256), "Long", ShowRule.Hide);
        rules.SetRule("chat", "Chat", (ShowRule)9);
        Assert.Single(rules.Ruled);
    }

    private string PathOf() => Path.Combine(_folder.Path, "notices.json");

    private NoticeRules Rules() => new(PathOf());
}
