using System.IO;
using System.Text.Json;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using LazyControl.Tests.Notices;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class NoticePageTests : IDisposable
{
    private const string Phone = "pc:phone";
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly AppInstance _instance;
    private readonly TestFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly FakePort _port = new();
    private readonly FakeNotices _notices = new();
    private readonly FakePlayers _players = new();
    private readonly List<JsonElement> _posts = [];
    private readonly List<NoticeCard> _cards = [];
    private readonly NoticeSharing _sharing;
    private readonly NoticeCenter _center;
    private readonly NoticePage _page;
    private readonly byte[] _png = Png(64, 64);
    private bool _isFullScreen;

    public NoticePageTests()
    {
        _instance = AppInstance.From(["--instance", _name]);
        var profiles = _folder.Profiles();
        profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone, SendsNotices = true });
        _sharing = new(_port, profiles, new(Path.Combine(_folder.Path, "notices.json")), _notices, _players, PicturePreview.Of, _clock);
        _center = new(_instance, _sharing, _notices, address => profiles.For(address)?.Name, () => _isFullScreen);
        _center.CardRequested += _cards.Add;
        _page = new(_center, address => profiles.For(address)?.Name, action => action(), json => _posts.Add(JsonDocument.Parse(json).RootElement), _clock);
        _port.Connect(Phone, 4);
    }

    public void Dispose()
    {
        _page.Dispose();
        _center.Dispose();
        _sharing.Dispose();
        _folder.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{_name}", throwOnMissingSubKey: false);
    }

    [Fact]
    public void AllSwitchesAreOffAtFirstAndKept()
    {
        Assert.Equal((false, false, false), (_center.IsShared, _center.ShowsPlayers, _center.IsQuiet));
        Do("""{"action":"sharedNotices","enabled":true}""");
        Do("""{"action":"shownPlayers","enabled":true}""");
        Do("""{"action":"quietNotices","enabled":true}""");
        Assert.Equal((true, true, true), (_center.IsShared, _center.ShowsPlayers, _center.IsQuiet));
        Assert.True(_instance.ReadSwitch("SharedNotices") && _instance.ReadSwitch("ShownPlayers") && _instance.ReadSwitch("QuietNotices"));
    }

    [Fact]
    public void ThePageGetsTheListOnlyWhileItIsOpen()
    {
        _center.SetShared(true);
        Arrive(1, "Early");
        Assert.Empty(_posts);
        Open();
        var entry = Last("notices").GetProperty("entries")[0];
        Assert.Equal(("pc:phone/1", "Phone", "Chat", "Early", "Shown", true), (entry.GetProperty("number").GetString(), entry.GetProperty("device").GetString(),
            entry.GetProperty("app").GetString(), entry.GetProperty("title").GetString(), entry.GetProperty("state").GetString(), entry.GetProperty("isCurrent").GetBoolean()));
        Do("""{"action":"noticesPage","enabled":false}""");
        _posts.Clear();
        Arrive(2, "Late");
        _clock.Advance(5);
        Assert.Empty(_posts);
    }

    [Fact]
    public void ThePageChangesAtMostFourTimesPerSecondAndEndsWithTheNewestState()
    {
        _center.SetShared(true);
        Open();
        _posts.Clear();
        for (var i = 0; i < 100; i++)
        {
            Arrive(1, $"State {i}");
            _clock.Advance(0.01);
        }
        _clock.Advance(1);
        Assert.InRange(_posts.Count, 1, 5);
        Assert.Equal("State 99", Last("notices").GetProperty("entries")[0].GetProperty("title").GetString());
    }

    [Fact]
    public void AWindowIsShownOnlyWhenNothingSpeaksAgainstIt()
    {
        _center.SetShared(true);
        Arrive(1, "Shown");
        Assert.Equal(("Phone", "Shown"), (_cards.Single().Device, _cards.Single().Notice.Title));
        _center.SetQuiet(true);
        Arrive(2, "Quiet");
        Assert.Single(_cards);
        Assert.False(_center.HasUnseen);
        _center.SetQuiet(false);
        _isFullScreen = true;
        Arrive(3, "Full screen");
        Assert.Single(_cards);
        Assert.True(_center.HasUnseen);
        Do("""{"action":"seeNotices"}""");
        Assert.False(_center.HasUnseen);
        _isFullScreen = false;
        _center.SetLocked(true);
        Arrive(4, "Locked");
        Assert.Single(_cards);
        Assert.True(_center.HasUnseen);
        _center.SetLocked(false);
        Arrive(5, "Again");
        Assert.Equal(2, _cards.Count);
    }

    [Fact]
    public void APictureIsPostedOnceAndRemadeFromItsPixels()
    {
        _center.SetShared(true);
        Open();
        var name = SmallPicture.NameOf(_png)!;
        Arrive(1, "One", name);
        _port.Receive(Phone, PcMessageType.Image, SmallPicture.Pack(name, _png));
        _clock.Advance(1);
        Arrive(1, "Two", name);
        _clock.Advance(1);
        var picture = _posts.Single(post => post.GetProperty("type").GetString() == "noticePicture");
        Assert.Equal((Phone, name), (picture.GetProperty("address").GetString(), picture.GetProperty("name").GetString()));
        Assert.StartsWith("data:image/png;base64,", picture.GetProperty("data").GetString());
    }

    [Fact]
    public void RulesAreChangedOnlyForAppsThatAreKnown()
    {
        _center.SetShared(true);
        Arrive(1, "One");
        Do("""{"action":"ruleApp","app":"chat","rule":"Hide"}""");
        Do("""{"action":"ruleApp","app":"other","rule":"Hide"}""");
        Do("""{"action":"hideApp","app":"other","enabled":true}""");
        Assert.Equal([new("chat", "Chat")], _sharing.Rules.Ruled);
        Assert.Empty(_sharing.Rules.Hidden);
        Open();
        var view = Last("notices");
        Assert.Empty(view.GetProperty("entries").EnumerateArray());
        Assert.Equal("Hide", view.GetProperty("apps")[0].GetProperty("rule").GetString());
        Do("""{"action":"ruleApp","app":"chat","rule":"Show"}""");
        Do("""{"action":"clearNotices"}""");
        Assert.Empty(_sharing.In.Devices);
    }

    [Fact]
    public void AReplyThatCannotBeSentIsAnswered()
    {
        _center.SetShared(true);
        Open();
        Arrive(1, "One");
        Do("""{"action":"replyNotice","address":"pc:phone","number":1,"text":"Yes"}""");
        var answer = Last("noticeReplied");
        Assert.Equal((1, "NotPossible"), (answer.GetProperty("id").GetInt32(), answer.GetProperty("state").GetString()));
    }

    [Fact]
    public void ThePlayerIsShownAndTakesOnlyKnownActions()
    {
        _center.SetShowsPlayers(true);
        Open();
        _port.Receive(Phone, PcMessageType.Playing, """{"state":"playing","app":"Music","track":2,"title":"Song","position":1000,"length":60000,"can":["pause","seek"]}""");
        _clock.Advance(1);
        Do("""{"action":"noticesPage","enabled":true}""");
        var player = Last("notices").GetProperty("players")[0];
        Assert.Equal(("Song", 2000, true), (player.GetProperty("title").GetString(), player.GetProperty("position").GetInt32(), player.GetProperty("isPlaying").GetBoolean()));
        Assert.Equal(["Pause", "Seek"], player.GetProperty("can").EnumerateArray().Select(action => action.GetString()));
    }

    [Theory]
    [InlineData("""{"action":"noticesPage"}""")]
    [InlineData("""{"action":"dismissNotice","address":"pc:phone"}""")]
    [InlineData("""{"action":"replyNotice","address":"pc:phone","number":1}""")]
    [InlineData("""{"action":"ruleApp","app":"chat","rule":"Loud"}""")]
    [InlineData("""{"action":"ruleApp","app":"chat","rule":1}""")]
    [InlineData("""{"action":"hideApp","app":"chat"}""")]
    [InlineData("""{"action":"player","address":"pc:phone","name":"Record"}""")]
    [InlineData("""{"action":"player","name":"Play"}""")]
    [InlineData("no json")]
    public void AnIncompleteCommandIsNone(string json) => Assert.Null(NoticeCommand.Parse(json));

    [Fact]
    public void TheTextOfACommandNamesNoContent() =>
        Assert.Equal("Reply", NoticeCommand.Parse("""{"action":"replyNotice","address":"pc:phone","number":1,"text":"Yes"}""")!.ToString());

    [Fact]
    public void ACardStaysSixSecondsAndAsLongAsThePointerIsOnIt()
    {
        var cards = new NoticeCards(_clock);
        Assert.True(cards.Add(Card(1)));
        _clock.Advance(4);
        Assert.True(cards.Add(Card(2)));
        Assert.True(cards.Add(Card(3)));
        Assert.False(cards.Add(Card(4)));
        _clock.Advance(2);
        cards.RemoveOver();
        Assert.Equal([2, 3], cards.Shown.Select(card => card.Notice.Id));
        cards.Hold(true);
        _clock.Advance(60);
        cards.RemoveOver();
        Assert.Equal([2, 3], cards.Shown.Select(card => card.Notice.Id));
        cards.Hold(false);
        _clock.Advance(5);
        cards.RemoveOver();
        Assert.Equal([2, 3], cards.Shown.Select(card => card.Notice.Id));
        _clock.Advance(1);
        cards.RemoveOver();
        Assert.Empty(cards.Shown);
    }

    [Fact]
    public void ACardFollowsItsNotificationAndKeepsItsTime()
    {
        var cards = new NoticeCards(_clock);
        cards.Add(Card(1));
        cards.Add(Card(2));
        cards.Add(Card(3));
        _clock.Advance(5);
        cards.Hold(true);
        cards.Renew(card => card.Notice.Id == 2 ? null : card.Notice with { Title = card.Notice.Id == 1 ? null : "Lan" });
        Assert.Equal([(1, null), (3, "Lan")], cards.Shown.Select(card => (card.Notice.Id, card.Notice.Title)));
        cards.Hold(false);
        _clock.Advance(5);
        cards.Renew(card => card.Notice with { Text = "New" });
        _clock.Advance(1);
        cards.RemoveOver();
        Assert.Empty(cards.Shown);
    }

    [Fact]
    public void AReadCommandAsTextNamesNoContent()
    {
        var message = typeof(NoticeCommand).GetNestedType("Message", System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal("Message", System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(message).ToString());
    }

    [Fact]
    public void TheWindowTakesThePointerButNeverTheFocus() => OnWindowThread(() =>
    {
        var window = new NoticeWindow(_center, () => Texts.For("en"));
        var style = GetWindowLong(new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle(), -20);
        Assert.Equal(0x08000080, style & 0x080000A0);
        Assert.False(window.ShowActivated || window.Focusable || window.IsVisible);
    });

    [Theory]
    [InlineData(true, "Reply: Chat|Dismiss: Chat")]
    [InlineData(false, "Dismiss: Chat")]
    public void ACardNamesTheDeviceAndIsReadOut(bool takesReply, string buttons) => OnWindowThread(() =>
    {
        var card = Card(1);
        var window = new NoticeWindow(_center, () => Texts.For("en"));
        var view = window.Build(card with { Notice = card.Notice with { Text = "Are you coming?", Reply = takesReply } });
        view.Measure(new(372, double.PositiveInfinity));
        view.Arrange(new(view.DesiredSize));
        var parts = Inside(view).ToList();
        var said = parts.Single(part => System.Windows.Automation.AutomationProperties.GetLiveSetting(part) == System.Windows.Automation.AutomationLiveSetting.Polite);
        Assert.Equal("Chat. From Phone. Lan. Are you coming?", System.Windows.Automation.AutomationProperties.GetName(said));
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement((System.Windows.UIElement)said);
        Assert.NotNull(peer);
        Assert.Equal(("Chat. From Phone. Lan. Are you coming?", System.Windows.Automation.AutomationLiveSetting.Polite), (peer.GetName(), peer.GetLiveSetting()));
        Assert.Equal(buttons, string.Join("|", parts.OfType<System.Windows.Controls.Button>().Select(System.Windows.Automation.AutomationProperties.GetName)));
        Assert.All(parts.OfType<System.Windows.Controls.Button>(), button => Assert.False(button.Focusable));
    });

    [Theory]
    [InlineData(64, 64, 64, 64)]
    [InlineData(1280, 640, 128, 64)]
    [InlineData(100, 4000, 3, 128)]
    [InlineData(4000, 2, 128, 1)]
    public void APictureIsMadeSmallEnough(int width, int height, int smallWidth, int smallHeight)
    {
        var small = SmallPng.Of(Png(width, height))!;
        Assert.NotNull(SmallPicture.NameOf(small));
        var frame = System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(small));
        Assert.Equal((smallWidth, smallHeight), (frame.PixelWidth, frame.PixelHeight));
    }

    [Fact]
    public void ACoverFullOfNoiseStillFits()
    {
        var small = SmallPng.Of(Png(600, 600, isNoise: true));
        Assert.NotNull(small);
        Assert.NotNull(SmallPicture.NameOf(small));
        Assert.Null(SmallPng.Of([1, 2, 3]));
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 1, null, null)]
    [InlineData(0, 100, 10, 5, 1, 15, 100)]
    [InlineData(0, 100, 10, 5, 0, 10, 100)]
    [InlineData(20, 100, 30, 5, 2, 20, 80)]
    [InlineData(0, 100, 98, 5, 1, 100, 100)]
    [InlineData(0, 100, 10, 400000, 1, 10, 100)]
    [InlineData(0, 100, 10, -5, 1, 10, 100)]
    public void ThePositionIsCountedFromTheLastReport(int start, int end, int position, int age, double speed, int? here, int? length)
    {
        var now = DateTimeOffset.UnixEpoch.AddYears(50);
        var timeline = PlayerTimeline.Of(Seconds(start), Seconds(end), Seconds(position), now - Seconds(age), speed, now);
        Assert.Equal((here, length), ((int?)timeline.Position?.TotalSeconds, (int?)timeline.Length?.TotalSeconds));

        static TimeSpan Seconds(int seconds) => TimeSpan.FromSeconds(seconds);
    }

    [Fact]
    public void TheTrayShowsThatSomethingWasNotSeen()
    {
        var texts = Texts.For("en");
        Assert.Equal("Lazy Control: new notifications", TrayLook.Tooltip(texts, null, hasUnseen: true));
        Assert.Equal(texts.Format("pill.controlled", "Tab"), TrayLook.Tooltip(texts, "Tab", hasUnseen: true));
        using var normal = TrayLook.DrawControlled(new(16, 16));
        using var icon = TrayLook.DrawUnseen(normal, new(16, 16));
        using var picture = icon.ToBitmap();
        Assert.Equal(System.Drawing.Color.FromArgb(0xd4, 0x2a, 0x3c), picture.GetPixel(12, 4));
    }

    private static IEnumerable<System.Windows.DependencyObject> Inside(System.Windows.DependencyObject part)
    {
        yield return part;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(part); i++)
            foreach (var inner in Inside(System.Windows.Media.VisualTreeHelper.GetChild(part, i))) yield return inner;
    }

    private static void OnWindowThread(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception error)
            {
                failure = error;
            }
            System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new InvalidOperationException(failure.ToString());
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    private static NoticeCard Card(int id) => new(Phone, "Phone", new(id, "Chat", "chat", "Lan", null, 0, Quiet: false, Reply: false, null));

    private static byte[] Png(int width, int height, bool isNoise = false)
    {
        var pixels = new byte[width * height * 4];
        if (isNoise) new Random(1).NextBytes(pixels);
        var source = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private void Open() => Do("""{"action":"noticesPage","enabled":true}""");

    private void Do(string json) => _page.Handle(NoticeCommand.Parse(json)!);

    private void Arrive(int id, string title, string? icon = null) =>
        _port.Receive(Phone, PcMessageType.Notice, PcJson.Write(new DeviceNotice(id, "Chat", "chat", title, null, 0, Quiet: false, Reply: false, icon)));

    private JsonElement Last(string type) => _posts.Last(post => post.GetProperty("type").GetString() == type);
}
