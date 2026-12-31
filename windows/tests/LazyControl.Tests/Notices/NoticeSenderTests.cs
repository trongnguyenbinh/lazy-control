using System.Buffers.Binary;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Notices;

public sealed class NoticeSenderTests : IDisposable
{
    private const string Icon = "b67f767864529f02a6a25ec7b4eed821";
    private readonly ManualClock _clock = new();
    private readonly List<string> _sent = [];
    private readonly NoticeSender _sender;
    private Task<bool> _sending = Task.FromResult(true);

    public NoticeSenderTests()
    {
        _sender = new(_clock);
        _sender.Begin(Send);
    }

    public void Dispose() => _sender.Dispose();

    [Fact]
    public void NothingGoesOutBeforeTheViewerAsks()
    {
        _sender.Update([Notice(1)]);
        Assert.Empty(Taken());
        _sender.SetWanted(true);
        Assert.Equal(["gone 0", "1 One quiet"], Taken());
        _sender.Update([Notice(1), Notice(2, "Two")]);
        Assert.Equal(["2 Two"], Taken());
        _sender.SetWanted(false);
        _sender.Update([Notice(1), Notice(3, "Three")]);
        Assert.Empty(Taken());
    }

    [Fact]
    public void AViewerWithoutPermissionGetsOnlyTheEmptyList()
    {
        _sender.SetWanted(true);
        Assert.Equal(["gone 0"], Taken());
        _sender.Update([Notice(1)]);
        Assert.Equal(["gone 0", "1 One quiet"], Taken());
        _sender.Update(null);
        Assert.Equal(["gone 0"], Taken());
        _sender.Update(null);
        _clock.Advance(5);
        Assert.Empty(Taken());
        _sender.Update([Notice(1)]);
        Assert.Equal(["gone 0", "1 One quiet"], Taken());
    }

    [Fact]
    public void AChangeIsQuietAndComesAtMostOncePerSecond()
    {
        Start();
        _sender.Update([Notice(1)]);
        _sender.Update([Notice(1, "Two")]);
        _sender.Update([Notice(1, "Three")]);
        Assert.Equal(["1 One"], Taken());
        _clock.Advance(0.9);
        Assert.Empty(Taken());
        _clock.Advance(0.1);
        Assert.Equal(["1 Three quiet"], Taken());
        _clock.Advance(5);
        Assert.Empty(Taken());
    }

    [Fact]
    public void ARemovedNoticeReplacesItsWaitingState()
    {
        Start();
        _sender.Update([Notice(1)]);
        _sender.Update([Notice(1, "Two")]);
        _sender.Update([]);
        Assert.Equal(["1 One", "gone 1"], Taken());
        _clock.Advance(5);
        Assert.Empty(Taken());
    }

    [Fact]
    public void AtMostTenGoOutPerSecond()
    {
        Start();
        _clock.Advance(1);
        _sender.Update([.. Enumerable.Range(1, 25).Select(id => Notice(id))]);
        Assert.Equal(10, Taken().Count);
        _clock.Advance(1);
        Assert.Equal(10, Taken().Count);
        _clock.Advance(1);
        Assert.Equal(5, Taken().Count);
    }

    [Fact]
    public void AtMostFiftyAreAtTheViewerAndTheOldestGoesFirst()
    {
        Start();
        _sender.Update([.. Enumerable.Range(1, 50).Select(id => Notice(id))]);
        _clock.Advance(10);
        Assert.Equal(50, Taken().Count);
        _sender.Update([.. Enumerable.Range(1, 51).Select(id => Notice(id))]);
        Assert.Equal(["gone 1", "51 One"], Taken());
    }

    [Fact]
    public async Task WhileASendWaitsOnlyTheNewestStateIsKept()
    {
        Start();
        var stalled = new TaskCompletionSource<bool>();
        _sending = stalled.Task;
        _sender.Update([Notice(1)]);
        for (var i = 0; i < 100; i++)
        {
            _clock.Advance(1);
            _sender.Update([Notice(1), Notice(2, $"State {i}")]);
        }
        Assert.Equal(["1 One"], Taken());
        _sending = Task.FromResult(true);
        stalled.SetResult(true);
        await Limits.Until(() => _sent.Count > 0);
        Assert.Equal(["2 State 99"], Taken());
    }

    [Fact]
    public void AnEchoIsLeftOutAndStaysOut()
    {
        Start();
        _sender.RememberFromViewer(Notice(9, "Echo"));
        _sender.Update([Notice(1, "Echo"), Notice(2, "Other")]);
        Assert.Equal(["2 Other"], Taken());
        _clock.Advance(120);
        _sender.Update([Notice(1, "Echo"), Notice(2, "Other")]);
        Assert.Empty(Taken());
        _sender.Update([Notice(1, "New"), Notice(2, "Other")]);
        Assert.Equal(["1 New"], Taken());
    }

    [Fact]
    public void ANewSessionStartsWithNothingAsked()
    {
        Start();
        _sender.Update([Notice(1, icon: Icon)]);
        Assert.True(_sender.HasNamed(Icon));
        _sender.End();
        _sender.Begin(Send);
        Assert.False(_sender.HasNamed(Icon));
        Assert.Equal(NoticeResult.NotPossible, _sender.Refuses(new(1, 1, NoticeAction.Dismiss, null), mayReply: true));
        Taken();
        _sender.Update([Notice(1, icon: Icon), Notice(2)]);
        Assert.Empty(Taken());
        _sender.SetWanted(true);
        Assert.Equal(["gone 0", "1 One quiet", "2 One quiet"], Taken());
    }

    [Fact]
    public void APictureIsNamedOnlyWhileThePermissionHolds()
    {
        Start();
        _sender.Update([Notice(1, icon: Icon)]);
        Assert.False(_sender.HasNamed("3c58373676a22a0280f7a2072f58c830"));
        _sender.Update(null);
        Assert.False(_sender.HasNamed(Icon));
    }

    [Fact]
    public void EachActionIsChecked()
    {
        Start();
        _sender.Update([Notice(1), Notice(2, reply: true)]);
        Assert.Null(Refuses(1, NoticeAction.Dismiss));
        Assert.Equal(NoticeResult.NotPossible, Refuses(3, NoticeAction.Dismiss));
        Assert.Equal(NoticeResult.NotPossible, Refuses(1, NoticeAction.Unknown));
        Assert.Equal(NoticeResult.NotPossible, Refuses(1, NoticeAction.Reply));
        Assert.Equal(NoticeResult.NotAllowed, Refuses(2, NoticeAction.Reply, mayReply: false));
        Assert.Null(Refuses(2, NoticeAction.Reply));
        _sender.Update([Notice(2, reply: true)]);
        Assert.Equal(NoticeResult.NotPossible, Refuses(1, NoticeAction.Dismiss));
        _sender.Update(null);
        Assert.Equal(NoticeResult.NotAllowed, Refuses(2, NoticeAction.Dismiss));
    }

    [Fact]
    public void MoreThanTenActionsPerSecondAreRefused()
    {
        Start();
        _sender.Update([Notice(1)]);
        for (var i = 0; i < 10; i++) Assert.Null(Refuses(1, NoticeAction.Dismiss));
        Assert.Equal(NoticeResult.NotPossible, Refuses(1, NoticeAction.Dismiss));
        _clock.Advance(1);
        Assert.Null(Refuses(1, NoticeAction.Dismiss));
    }

    private static DeviceNotice Notice(int id, string title = "One", bool reply = false, string? icon = null) =>
        new(id, "Chat", "chat", title, null, 0, Quiet: false, reply, icon);

    private NoticeResult? Refuses(int id, NoticeAction action, bool mayReply = true) => _sender.Refuses(new(1, id, action, null), mayReply);

    private void Start()
    {
        _sender.Update([]);
        _sender.SetWanted(true);
        _clock.Advance(1);
        Taken();
    }

    private Task<bool> Send(PcMessageType type, byte[] content)
    {
        _sent.Add(type == PcMessageType.NoticeGone ? $"gone {BinaryPrimitives.ReadInt32LittleEndian(content)}" : Text(DeviceNotice.Read(content)));
        return _sending;
    }

    private static string Text(DeviceNotice notice) => $"{notice.Id} {notice.Title}{(notice.Quiet ? " quiet" : "")}";

    private List<string> Taken()
    {
        List<string> taken = [.. _sent];
        _sent.Clear();
        return taken;
    }
}
