using System.Buffers.Binary;
using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Notices;

public sealed class NoticeSharingTests : IDisposable
{
    private const string Phone = "pc:phone";
    private const string Icon = "b67f767864529f02a6a25ec7b4eed821";
    private readonly TestFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly FakePort _port = new();
    private readonly FakeNotices _notices = new();
    private readonly FakePlayers _players = new();
    private readonly DeviceProfileStore _profiles;
    private readonly NoticeRules _rules;
    private readonly NoticeSharing _sharing;
    private readonly ConcurrentQueue<(PcMessageType Type, byte[] Content)> _sent = [];
    private readonly ConcurrentQueue<StatusMessage> _told = [];
    private readonly ConcurrentQueue<string> _announced = [];
    private readonly byte[] _png = SmallPicture.Read(Samples.Bytes("noticeMessages", "image, icon of an app", "content")).Png;
    private bool _canDecode = true;

    public NoticeSharingTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        _rules = new(Path.Combine(_folder.Path, "notices.json"));
        _port.OnSent = (_, type, content) => _sent.Enqueue((type, content));
        _sharing = new(_port, _profiles, _rules, _notices, _players, png => _canDecode ? png : null, _clock);
        _sharing.Notice += _told.Enqueue;
        _sharing.In.Announced += (_, notice) => _announced.Enqueue(notice.Title ?? "");
    }

    public void Dispose()
    {
        _sharing.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task WithoutAnyPermissionBothAnswersAreNo()
    {
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 0");
        _port.Receive(Phone, PcMessageType.NoticesOn, [1]);
        _port.Receive(Phone, PcMessageType.PlayingOn, [1]);
        await Sees("NoticeGone 0", "Playing Off");
        _notices.Show(Message("a"));
        _players.Show(Song());
        await SeesNothing();
        Assert.False(_notices.IsOn);
        Assert.False(_players.IsOn);
    }

    [Fact]
    public async Task ADeviceOfALowerVersionGetsNoneOfTheseMessages()
    {
        _sharing.SetSharesNotices(true);
        Allow(profile => profile.WithReceivesNotices(true).WithSendsNotices(true).WithSeesPlaying(true));
        _port.Connect(Phone, 3);
        _notices.Show(Message("a"));
        await SeesNothing();
    }

    [Fact]
    public async Task TheSwitchThePermissionAndTheViewerAllHaveToAgree()
    {
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 0");
        _port.Receive(Phone, PcMessageType.NoticesOn, [1]);
        await Sees("NoticeGone 0");
        Allow(profile => profile.WithReceivesNotices(true));
        _notices.Show(Message("a"));
        await SeesNothing();
        _sharing.SetSharesNotices(true);
        await Sees("NoticeGone 0", "Notice Lan quiet");
        Assert.True(_notices.IsOn);
        _notices.Show(Message("a"), Message("b", "New"));
        await Sees("Notice New");
        Allow(profile => profile.WithReceivesNotices(false));
        await Sees("NoticeGone 0");
        _notices.Show(Message("c"));
        await SeesNothing();
        Assert.False(_notices.IsOn);
    }

    [Fact]
    public async Task LostAccessEmptiesTheListAndRegainedAccessFillsItQuietly()
    {
        await StartSourceAsync();
        _notices.Show(Message("a"));
        await Sees("Notice Lan");
        _notices.SetAccess(NoticeAccess.Refused);
        await Sees("NoticeGone 0");
        _notices.SetAccess(NoticeAccess.Allowed);
        await SeesNothing();
        _notices.Show(Message("a"), Message("b", "New"));
        await Sees("NoticeGone 0", "Notice Lan quiet", "Notice New quiet");
    }

    [Fact]
    public async Task ACodeAHiddenAppAndTheOwnAppStayHere()
    {
        await StartSourceAsync();
        _notices.Show(Message("a") with { Title = "Bank", Text = "Your code is 123456" },
            Message("b") with { AppId = "LazyControl.exe", App = "Lazy Control" });
        var (type, content) = await NextAsync();
        Assert.Equal(PcMessageType.Notice, type);
        var notice = DeviceNotice.Read(content);
        Assert.Equal(("Chat", null, null), (notice.App, notice.Title, notice.Text));
        await SeesNothing();
        _sharing.Rules.SetHidden("chat", "Chat", true);
        await Sees("NoticeGone 1");
        Assert.Equal([new("chat", "Chat")], _sharing.Out.Apps.With([]));
    }

    [Fact]
    public async Task ActionsAreCheckedAndAnswered()
    {
        await StartSourceAsync();
        _notices.Show(Message("a"));
        await Sees("Notice Lan");
        Do("""{"request":1,"id":1,"action":"dismiss"}""");
        Do("""{"request":2,"id":9,"action":"dismiss"}""");
        Do("""{"request":3,"id":1,"action":"archive"}""");
        Do("""{"request":4,"id":1,"action":"reply","text":"Yes"}""");
        await Sees("NoticeDone 1 Done", "NoticeDone 2 NotPossible", "NoticeDone 3 NotPossible", "NoticeDone 4 NotAllowed");
        Assert.Equal(["a"], _notices.Dismissed);
        Allow(profile => profile.WithRepliesToNotices(true));
        Do("""{"request":5,"id":1,"action":"reply","text":"Yes"}""");
        _notices.CanDismiss = false;
        Do("""{"request":6,"id":1,"action":"dismiss"}""");
        await Sees("NoticeDone 5 NotPossible", "NoticeDone 6 NotPossible");
        Allow(profile => profile.WithReceivesNotices(false));
        Do("""{"request":7,"id":1,"action":"dismiss"}""");
        await Sees("NoticeGone 0", "NoticeDone 7 NotAllowed");
        Assert.Single(_notices.Dismissed);
    }

    [Fact]
    public async Task APictureIsGivenOnlyAfterItWasNamedAndWhileAllowed()
    {
        await StartSourceAsync();
        _port.Receive(Phone, PcMessageType.ImageAsk, SmallPicture.BytesOf(Icon));
        await SeesNothing();
        _notices.Show(Message("a") with { Icon = _png });
        await Sees("Notice Lan");
        _port.Receive(Phone, PcMessageType.ImageAsk, SmallPicture.BytesOf(Icon));
        var (type, content) = await NextAsync();
        Assert.Equal((PcMessageType.Image, Icon), (type, SmallPicture.Read(content).Name));
        for (var i = 0; i < 25; i++) _port.Receive(Phone, PcMessageType.ImageAsk, SmallPicture.BytesOf(Icon));
        await Limits.Until(() => _sent.Count >= 19);
        await Task.Delay(100);
        Assert.Equal(19, _sent.Count);
        _sent.Clear();
        _clock.Advance(2);
        Allow(profile => profile.WithReceivesNotices(false));
        await Sees("NoticeGone 0");
        _port.Receive(Phone, PcMessageType.ImageAsk, SmallPicture.BytesOf(Icon));
        await SeesNothing();
    }

    [Fact]
    public async Task WhatArrivesIsListedAndAnnouncedOnlyWhenAsked()
    {
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 0");
        Arrive(1, "Early");
        Assert.Empty(_sharing.In.Devices);
        _sharing.SetSharesNotices(true);
        Allow(profile => profile.WithSendsNotices(true));
        await Sees("NoticesOn 1");
        Arrive(1, "Loud");
        Arrive(2, "Quiet", isQuiet: true);
        Assert.Equal(["Loud"], _announced);
        Assert.Equal(["Loud", "Quiet"], Titles());
        _port.Receive(Phone, PcMessageType.NoticeGone, PcMessage.Number(1));
        Assert.Equal(["Quiet"], Titles());
        _port.Disconnect(Phone);
        Assert.Equal((false, 1), (_sharing.In.Devices.Single().IsCurrent, _sharing.In.Devices.Single().Entries.Count));
        Allow(profile => profile.WithSendsNotices(false));
        Assert.Empty(_sharing.In.Devices);
    }

    [Fact]
    public async Task TheRuleOfAnAppDecidesWhatIsShown()
    {
        await StartViewerAsync();
        _rules.SetRule("chat", "Chat", ShowRule.ListOnly);
        Arrive(1, "Listed");
        Assert.Empty(_announced);
        Assert.Equal(["Listed"], Titles());
        _rules.SetRule("chat", "Chat", ShowRule.Hide);
        Assert.Empty(_sharing.In.Devices);
        _rules.SetRule("chat", "Chat", ShowRule.Show);
        Assert.Equal(["Listed"], Titles());
    }

    [Fact]
    public async Task AtMostTenAreAnnouncedPerMinute()
    {
        await StartViewerAsync();
        for (var id = 1; id <= 15; id++) Arrive(id, $"{id}");
        Assert.Equal(10, _announced.Count);
        _clock.Advance(60);
        Arrive(16, "16");
        Assert.Equal(11, _announced.Count);
    }

    [Fact]
    public async Task AFloodTurnsTheNotificationsOfThatDeviceOff()
    {
        await StartViewerAsync();
        for (var i = 0; i < 300; i++) Arrive(1 + i % 5, $"{i}");
        Assert.True(_profiles.For(Phone)!.SendsNotices);
        Arrive(1, "One more");
        Assert.False(_profiles.For(Phone)!.SendsNotices);
        Assert.Equal([new(MessageId.NoticesTooMany, "Phone")], _told);
        Assert.Empty(_sharing.In.Devices);
        await Sees("NoticesOn 0");
        Arrive(2, "Late");
        Assert.Empty(_sharing.In.Devices);
    }

    [Fact]
    public async Task ADismissGoesToTheSourceAndComesBackWhenItStays()
    {
        await StartViewerAsync();
        Arrive(1, "One");
        _sharing.In.Dismiss(Phone, 1);
        Assert.Empty(_sharing.In.Devices);
        await Sees("""NoticeAct {"request":1,"id":1,"action":"dismiss"}""");
        _clock.Advance(5);
        Assert.Equal(NoticeState.NotConfirmed, _sharing.In.Devices.Single().Entries.Single().State);
        _sharing.In.Clear();
        Assert.Empty(_sharing.In.Devices);
        await SeesNothing();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADismissThatWaitsDoesNotComeBackAfterThePermissionEnds(bool isRemoved)
    {
        await StartViewerAsync();
        Arrive(1, "One");
        _sharing.In.Dismiss(Phone, 1);
        Allow(profile => isRemoved ? profile.Revoked() : profile.WithSendsNotices(false));
        _clock.Advance(5);
        Assert.Empty(_sharing.In.Devices);
        Allow(profile => (isRemoved ? profile.Approve() : profile).WithSendsNotices(true));
        Assert.Empty(_sharing.In.Devices);
    }

    [Fact]
    public async Task EachActionWaitsForItsOwnFiveSeconds()
    {
        await StartViewerAsync();
        Arrive(1, "One");
        Arrive(2, "Two");
        _sharing.In.Dismiss(Phone, 1);
        _clock.Advance(4);
        _sharing.In.Dismiss(Phone, 2);
        _clock.Advance(1);
        Assert.Equal(["One"], Titles());
        _clock.Advance(3.9);
        Assert.Equal(["One"], Titles());
        _clock.Advance(0.1);
        Assert.Equal(["One", "Two"], Titles());
    }

    [Fact]
    public async Task WhatArrivesWhileThePermissionEndsIsNotKept()
    {
        await StartViewerAsync();
        WhileTheNextIsRead(profile => profile.WithSendsNotices(false));
        Arrive(1, "One");
        Assert.False(_profiles.For(Phone)!.SendsNotices);
        Allow(profile => profile.WithSendsNotices(true));
        Assert.Empty(_sharing.In.Devices);
        Assert.Empty(_announced);
    }

    [Fact]
    public async Task APlayerThatArrivesWhileTheDeviceIsRemovedIsNotKept()
    {
        _sharing.SetShowsPlayers(true);
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 1");
        WhileTheNextIsRead(profile => profile.Revoked());
        Play("Song");
        Assert.False(_profiles.For(Phone)!.Approved);
        Assert.Empty(_sharing.PlayersIn.Devices);
    }

    [Fact]
    public async Task AfterAFloodTheUserCanTurnItOnAgainAtOnce()
    {
        await StartViewerAsync();
        for (var i = 0; i < 301; i++) Arrive(1 + i % 5, $"{i}");
        Assert.False(_profiles.For(Phone)!.SendsNotices);
        Allow(profile => profile.WithSendsNotices(true));
        Arrive(1, "Again");
        Assert.True(_profiles.For(Phone)!.SendsNotices);
        Assert.Equal(["Again"], Titles());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterAFloodThePlayerCanBeShownAgainAtOnce(bool isSwitched)
    {
        _sharing.SetShowsPlayers(true);
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 1");
        for (var i = 0; i < 151; i++) Play($"{i}");
        Assert.True(_sharing.PlayersIn.Devices.Single().IsStopped);
        if (isSwitched)
        {
            _sharing.SetShowsPlayers(false);
            _sharing.SetShowsPlayers(true);
        }
        else _sharing.PlayersIn.AskAgain(Phone);
        Play("Again");
        var shown = _sharing.PlayersIn.Devices.Single();
        Assert.Equal((false, "Again"), (shown.IsStopped, shown.State.Title));
    }

    [Fact]
    public async Task ANewAppOfThisPcIsTold()
    {
        await StartSourceAsync();
        List<int> known = [];
        _sharing.Changed += () => known.Add(_sharing.Out.Apps.With([]).Count);
        _notices.Show(Message("a"));
        Assert.Equal([1], known);
        _notices.Show(Message("a"), Message("b", "Other"));
        Assert.Equal([1], known);
        Allow(profile => profile.WithSeesPlaying(true));
        _players.Show(Song());
        _port.Receive(Phone, PcMessageType.PlayingOn, [1]);
        Assert.Equal([1, 2], known);
    }

    [Fact]
    public async Task AReplyIsSentOnceAndItsResultIsTold()
    {
        await StartViewerAsync();
        var results = new ConcurrentQueue<(int, NoticeState)>();
        _sharing.In.Replied += (_, id, state) => results.Enqueue((id, state));
        Arrive(1, "One", takesReply: true);
        Assert.False(_sharing.In.Reply(Phone, 1, " \t "));
        Assert.True(_sharing.In.Reply(Phone, 1, "Yes\r\nAt 7"));
        Assert.False(_sharing.In.Reply(Phone, 1, "Yes"));
        await Sees("""NoticeAct {"request":1,"id":1,"action":"reply","text":"Yes\nAt 7"}""");
        _clock.Advance(20);
        Assert.Equal([(1, NoticeState.NotConfirmed)], results);
        await SeesNothing();
    }

    [Fact]
    public async Task WhatTheViewerSentDoesNotGoBackToIt()
    {
        await StartSourceAsync();
        Allow(profile => profile.WithSendsNotices(true));
        await Sees("NoticesOn 1");
        Arrive(5, "Lan", text: "Are you coming?");
        _notices.Show(Message("a"), Message("b", "Other"));
        await Sees("Notice Other");
    }

    [Fact]
    public async Task APictureIsAskedForOnceAndDroppedWithThePermission()
    {
        await StartViewerAsync();
        Arrive(1, "One", icon: Icon);
        Arrive(2, "Two", icon: Icon);
        await Sees("ImageAsk");
        _port.Receive(Phone, PcMessageType.Image, SmallPicture.Pack(Icon, _png));
        Assert.Equal(_png, _sharing.PictureOf(Phone, Icon));
        Assert.Null(_sharing.PictureOf("pc:other", Icon));
        Allow(profile => profile.WithSendsNotices(false));
        Assert.Null(_sharing.PictureOf(Phone, Icon));
    }

    [Fact]
    public async Task APictureNobodyAskedForOrThatCannotBeReadIsDropped()
    {
        await StartViewerAsync();
        _port.Receive(Phone, PcMessageType.Image, SmallPicture.Pack(Icon, _png));
        Assert.Null(_sharing.PictureOf(Phone, Icon));
        _canDecode = false;
        Arrive(1, "One", icon: Icon);
        await Sees("ImageAsk");
        _port.Receive(Phone, PcMessageType.Image, SmallPicture.Pack(Icon, _png));
        Assert.Null(_sharing.PictureOf(Phone, Icon));
    }

    [Fact]
    public async Task ThePlayerOfThisPcIsSentAndControlledOnlyWithThePermission()
    {
        _players.Show(Song());
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 0");
        _port.Receive(Phone, PcMessageType.PlayingOn, [1]);
        await Sees("Playing Off");
        _port.Receive(Phone, PcMessageType.PlayingAct, """{"action":"pause"}""");
        Allow(profile => profile.WithSeesPlaying(true));
        var (_, content) = await NextAsync();
        var state = LazyControl.Core.Playing.Read(content);
        Assert.Equal((PlayerState.Playing, "Music", 1, "Song", 60_000), (state.State, state.App, state.Track, state.Title, state.Length));
        Assert.True(_players.IsOn);
        Assert.Empty(_players.Acts);
        _port.Receive(Phone, PcMessageType.PlayingAct, """{"action":"pause"}""");
        _port.Receive(Phone, PcMessageType.PlayingAct, """{"action":"next"}""");
        _port.Receive(Phone, PcMessageType.PlayingAct, """{"action":"seek","track":1,"position":90000}""");
        Assert.Equal([(PlayerAction.Pause, null), (PlayerAction.Seek, TimeSpan.FromSeconds(60))], _players.Acts);
        _sharing.Rules.SetHidden("music", "Music", true);
        await Sees("Playing None");
        _sharing.Rules.SetHidden("music", "Music", false);
        await Sees("Playing Playing");
        _players.Show(Song() with { Title = "Next" });
        Assert.Equal(2, LazyControl.Core.Playing.Read((await NextAsync()).Content).Track);
        _clock.Advance(1);
        Allow(profile => profile.WithSeesPlaying(false));
        await Sees("Playing Off");
        Assert.False(_players.IsOn);
    }

    [Fact]
    public async Task AnActionNamesThePlayerThatTheDeviceWasShown()
    {
        _players.Show(Song());
        Allow(profile => profile.WithSeesPlaying(true));
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 0");
        _port.Receive(Phone, PcMessageType.PlayingOn, [1]);
        await Sees("Playing Playing");
        _players.ChangeUnnoticed(Song() with { AppId = "browser", App = "Browser" });
        _port.Receive(Phone, PcMessageType.PlayingAct, """{"action":"pause"}""");
        Assert.Equal(["music"], _players.ActedOn);
    }

    [Fact]
    public async Task AShownNotificationIsFoundAsItIsNow()
    {
        await StartViewerAsync();
        Arrive(1, "Lan", text: "Your code");
        Assert.Equal("Lan", _sharing.In.Find(Phone, 1)?.Title);
        Arrive(1, "Changed");
        Assert.Equal(("Changed", null), (_sharing.In.Find(Phone, 1)?.Title, _sharing.In.Find(Phone, 1)?.Text));
        Assert.Null(_sharing.In.Find(Phone, 2));
        _rules.SetRule("chat", "Chat", ShowRule.Hide);
        Assert.Null(_sharing.In.Find(Phone, 1));
        _rules.SetRule("chat", "Chat", ShowRule.Show);
        _sharing.In.Dismiss(Phone, 1);
        Assert.Null(_sharing.In.Find(Phone, 1));
    }

    [Theory]
    [InlineData(typeof(DeviceNotice), "Fields")]
    [InlineData(typeof(NoticeAct), "Body")]
    [InlineData(typeof(NoticeAct), "Fields")]
    [InlineData(typeof(LazyControl.Core.Playing), "Fields")]
    public void AMessageAsTextNamesNoContent(Type message, string part)
    {
        var fields = message.GetNestedType(part, System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal(part, System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(fields).ToString());
    }

    [Theory]
    [InlineData(0, null, 100)]
    [InlineData(-1, null, 100)]
    [InlineData(2, 5000, 200)]
    [InlineData(50, 5000, 1000)]
    public async Task AWrongSpeedIsLeftOutWithThePosition(double speed, int? position, int sent)
    {
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 0");
        Allow(profile => profile.WithSeesPlaying(true));
        _players.Show(Song() with { Speed = speed, Position = TimeSpan.FromSeconds(5) });
        _port.Receive(Phone, PcMessageType.PlayingOn, [1]);
        var state = LazyControl.Core.Playing.Read((await NextAsync()).Content);
        Assert.Equal((position, sent), (state.Position, state.Speed));
    }

    [Fact]
    public async Task ThePlayerOfADeviceIsShownAndStopsWhenItFloods()
    {
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 0");
        Play("Early");
        Assert.Empty(_sharing.PlayersIn.Devices);
        _sharing.SetShowsPlayers(true);
        await Sees("PlayingOn 1");
        Play("Song");
        var shown = _sharing.PlayersIn.Devices.Single();
        Assert.Equal((Phone, true, false, "Song"), (shown.Address, shown.IsCurrent, shown.IsStopped, shown.State.Title));
        _sharing.PlayersIn.Act(Phone, PlayerAction.Next, null, null);
        _sharing.PlayersIn.Act(Phone, PlayerAction.Pause, null, null);
        await Sees("""PlayingAct {"action":"pause"}""");
        for (var i = 0; i < 150; i++) Play($"{i}");
        Assert.Equal([new(MessageId.PlayerTooMany, "Phone")], _told);
        Assert.True(_sharing.PlayersIn.Devices.Single().IsStopped);
        await Sees("PlayingOn 0");
        _clock.Advance(10);
        _sharing.PlayersIn.AskAgain(Phone);
        await Sees("PlayingOn 1");
        Play("Again");
        _port.Receive(Phone, PcMessageType.Playing, """{"state":"none"}""");
        Assert.Empty(_sharing.PlayersIn.Devices);
    }

    [Fact]
    public async Task ADeviceThatIsRemovedLeavesNothing()
    {
        await StartViewerAsync();
        _sharing.SetShowsPlayers(true);
        await Sees("PlayingOn 1");
        Arrive(1, "One");
        Play("Song");
        _profiles.Update(Phone, saved => saved!.Revoked());
        Assert.Empty(_sharing.In.Devices);
        Assert.Empty(_sharing.PlayersIn.Devices);
    }

    private static SystemNotice Message(string key, string title = "Lan") =>
        new(key, "chat", "Chat", title, "Are you coming?", DateTimeOffset.UnixEpoch);

    private static SystemPlayer Song() => new("music", "Music", IsPlaying: true, "Song", "Artist", TimeSpan.Zero, TimeSpan.FromSeconds(60), 1,
        [PlayerAction.Pause, PlayerAction.Seek], ReadAt: 0);

    private async Task StartSourceAsync()
    {
        _sharing.SetSharesNotices(true);
        Allow(profile => profile.WithReceivesNotices(true));
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 0", "PlayingOn 0");
        _port.Receive(Phone, PcMessageType.NoticesOn, [1]);
        await Sees("NoticeGone 0");
    }

    private async Task StartViewerAsync()
    {
        _sharing.SetSharesNotices(true);
        Allow(profile => profile.WithSendsNotices(true));
        _port.Connect(Phone, 4);
        await Sees("NoticesOn 1", "PlayingOn 0");
    }

    private void Allow(Func<DeviceProfile, DeviceProfile> change) => _profiles.Update(Phone, saved => change(saved!));

    private void WhileTheNextIsRead(Func<DeviceProfile, DeviceProfile> change) => _clock.OnRead = () =>
    {
        _clock.OnRead = null;
        Allow(change);
    };

    private void Do(string json) => _port.Receive(Phone, PcMessageType.NoticeAct, json);

    private void Arrive(int id, string title, bool isQuiet = false, bool takesReply = false, string? text = null, string? icon = null) =>
        _port.Receive(Phone, PcMessageType.Notice, PcJson.Write(new DeviceNotice(id, "Chat", "chat", title, text, 0, isQuiet, takesReply, icon)));

    private void Play(string title) => _port.Receive(Phone, PcMessageType.Playing,
        $$"""{"state":"playing","app":"Music","track":1,"title":"{{title}}","can":["pause"]}""");

    private List<string?> Titles() => [.. _sharing.In.Devices.SelectMany(device => device.Entries).Select(entry => entry.Notice.Title)];

    private async Task Sees(params string[] expected)
    {
        await Limits.Until(() => _sent.Count >= expected.Length);
        List<string> seen = [];
        while (_sent.TryDequeue(out var message)) seen.Add(Describe(message.Type, message.Content));
        Assert.Equal(expected.Order(), seen.Order());
    }

    private async Task SeesNothing()
    {
        await Task.Delay(100);
        Assert.Equal([], _sent.Select(message => Describe(message.Type, message.Content)));
    }

    private async Task<(PcMessageType Type, byte[] Content)> NextAsync()
    {
        (PcMessageType, byte[]) next = default;
        await Limits.Until(() => _sent.TryDequeue(out next));
        return next;
    }

    private static string Describe(PcMessageType type, byte[] content) => type switch
    {
        PcMessageType.NoticesOn or PcMessageType.PlayingOn => $"{type} {content[0]}",
        PcMessageType.NoticeGone => $"{type} {BinaryPrimitives.ReadInt32LittleEndian(content)}",
        PcMessageType.Notice when DeviceNotice.Read(content) is var notice => $"{type} {notice.Title}{(notice.Quiet ? " quiet" : "")}",
        PcMessageType.NoticeDone when NoticeDone.Read(content) is var done => $"{type} {done.Request} {done.Result}",
        PcMessageType.Playing => $"{type} {LazyControl.Core.Playing.Read(content).State}",
        PcMessageType.NoticeAct or PcMessageType.PlayingAct => $"{type} {System.Text.Encoding.UTF8.GetString(content)}",
        _ => $"{type}"
    };
}
