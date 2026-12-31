using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Notices;

public sealed class PictureStoreTests
{
    private readonly ManualClock _clock = new();
    private readonly PictureStore _store;

    public PictureStoreTests() => _store = new(_clock);

    [Fact]
    public void AsksOnceForWhatItDoesNotHave()
    {
        _store.Want("a");
        _store.Want("a");
        Assert.Equal(["a"], _store.TakeQuestions());
        _store.Want("a");
        Assert.Empty(_store.TakeQuestions());
        Assert.True(_store.TakeAnswer("a"));
        Assert.False(_store.TakeAnswer("a"));
        Assert.False(_store.TakeAnswer("b"));
        _store.Hold("a", [1]);
        _store.Want("a");
        Assert.Empty(_store.TakeQuestions());
        Assert.Equal([1], _store.Find("a")!);
        Assert.Null(_store.Find("b"));
    }

    [Fact]
    public void AtMostTenQuestionsAreOpenAndOneEndsAfterTenSeconds()
    {
        for (var i = 0; i < 12; i++) _store.Want($"{i}");
        Assert.Equal(10, _store.TakeQuestions().Count);
        Assert.Empty(_store.TakeQuestions());
        _store.TakeAnswer("0");
        Assert.Equal(["10"], _store.TakeQuestions());
        _clock.Advance(10);
        Assert.Equal(["11"], _store.TakeQuestions());
        Assert.False(_store.TakeAnswer("1"));
        _store.Want("1");
        Assert.Equal(["1"], _store.TakeQuestions());
    }

    [Fact]
    public void HoldsSixtyFourAndDropsTheOneNotUsedForTheLongestTime()
    {
        for (var i = 0; i < 64; i++) _store.Hold($"{i}", [1]);
        Assert.NotNull(_store.Find("0"));
        _store.Hold("64", [1]);
        Assert.NotNull(_store.Find("0"));
        Assert.Null(_store.Find("1"));
        Assert.NotNull(_store.Find("2"));
    }

    [Fact]
    public void TheEndOfTheSessionForgetsQuestionsButNotPictures()
    {
        _store.Hold("a", [1]);
        _store.Want("b");
        _store.TakeQuestions();
        _store.EndSession();
        Assert.False(_store.TakeAnswer("b"));
        Assert.NotNull(_store.Find("a"));
    }
}
