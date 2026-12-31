using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Notices;

public sealed class NoticeListTests
{
    private readonly ManualClock _clock = new();
    private readonly NoticeList _list;

    public NoticeListTests()
    {
        _list = new(_clock);
        _list.Begin();
    }

    [Fact]
    public void ANoticeReplacesTheOneWithItsNumberAndKeepsItsPlace()
    {
        Put(1, "One");
        Put(2, "Two");
        Put(1, "Changed");
        Assert.Equal(["Changed", "Two"], Titles());
        _list.Remove(1);
        _list.Remove(99);
        Assert.Equal(["Two"], Titles());
        _list.Remove(0);
        Assert.Empty(_list.Entries);
    }

    [Fact]
    public void TheOldestGoesAboveFifty()
    {
        for (var id = 1; id <= 51; id++) Put(id, $"{id}");
        Assert.Equal((50, "2", "51"), (_list.Entries.Count, Titles()[0], Titles()[^1]));
    }

    [Fact]
    public void ADismissedNoticeIsHiddenAtOnceAndGoesWithTheAnswerOfTheSource()
    {
        Put(1, "One");
        Assert.Equal(new(1, 1, NoticeAction.Dismiss, null), _list.Act(1, NoticeAction.Dismiss));
        Assert.Empty(_list.Entries);
        Assert.Null(_list.Act(1, NoticeAction.Dismiss));
        Assert.Null(_list.Settle(new(1, NoticeResult.Done)));
        _list.Remove(1);
        _clock.Advance(6);
        Assert.Empty(_list.Expire());
    }

    [Theory]
    [InlineData(NoticeResult.NotAllowed, NoticeState.NotAllowed)]
    [InlineData(NoticeResult.NotPossible, NoticeState.NotPossible)]
    public void ARefusedDismissBringsTheNoticeBack(NoticeResult result, NoticeState state)
    {
        Put(1, "One");
        _list.Act(1, NoticeAction.Dismiss);
        Assert.Equal(new(1, NoticeAction.Dismiss, state), _list.Settle(new(1, result)));
        Assert.Equal(state, _list.Entries.Single().State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADismissedNoticeThatStaysComesBackAfterFiveSeconds(bool isAnswered)
    {
        Put(1, "One");
        _list.Act(1, NoticeAction.Dismiss);
        if (isAnswered) _list.Settle(new(1, NoticeResult.Done));
        _clock.Advance(4.9);
        Assert.Empty(_list.Expire());
        Assert.Empty(_list.Entries);
        _clock.Advance(0.1);
        Assert.Equal([new(1, NoticeAction.Dismiss, NoticeState.NotConfirmed)], _list.Expire());
        Assert.Equal(NoticeState.NotConfirmed, _list.Entries.Single().State);
    }

    [Fact]
    public void AReplyGoesOnlyToANoticeThatTakesOne()
    {
        Put(1, "One");
        Put(2, "Two", reply: true);
        Assert.Null(_list.Act(1, NoticeAction.Reply, "Yes"));
        Assert.Null(_list.Act(2, NoticeAction.Reply));
        Assert.Null(_list.Act(3, NoticeAction.Reply, "Yes"));
        Assert.Equal(new(1, 2, NoticeAction.Reply, "Yes"), _list.Act(2, NoticeAction.Reply, "Yes"));
        Assert.Null(_list.Act(2, NoticeAction.Reply, "Yes"));
        Assert.Equal(new(2, NoticeAction.Reply, NoticeState.Replied), _list.Settle(new(1, NoticeResult.Done)));
        Assert.Null(_list.Settle(new(1, NoticeResult.Done)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheResultOfAReplyArrivesAlsoWhenTheNoticeChangedOrWent(bool isGone)
    {
        Put(1, "One", reply: true);
        _list.Act(1, NoticeAction.Reply, "Yes");
        if (isGone) _list.Remove(1);
        else Put(1, "Changed", reply: true);
        Assert.Equal(new(1, NoticeAction.Reply, NoticeState.Replied), _list.Settle(new(1, NoticeResult.Done)));
    }

    [Fact]
    public void TheEndOfTheSessionKeepsTheListWithoutActions()
    {
        Put(1, "One");
        Put(2, "Two");
        _list.Act(1, NoticeAction.Dismiss);
        Assert.Equal([new(1, NoticeAction.Dismiss, NoticeState.NotConfirmed)], _list.End());
        Assert.False(_list.IsCurrent);
        Assert.Equal(["One", "Two"], Titles());
        Assert.Null(_list.Act(2, NoticeAction.Dismiss));
        _list.Begin();
        Assert.Equal(1, _list.Act(2, NoticeAction.Dismiss)!.Request);
    }

    private void Put(int id, string title, bool reply = false) => _list.Put(new(id, "Chat", "chat", title, null, 0, Quiet: false, reply, null));

    private List<string?> Titles() => [.. _list.Entries.Select(entry => entry.Notice.Title)];
}
