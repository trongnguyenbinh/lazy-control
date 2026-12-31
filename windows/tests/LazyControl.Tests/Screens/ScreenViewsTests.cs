using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Screens;

public sealed class ScreenViewsTests : IDisposable
{
    private const string Desk = "pc:desk";
    private const string Phone = "pc:phone";
    private readonly TestFolder _folder = new();
    private readonly ScreenPort _port = new();
    private readonly ManualClock _clock = new();
    private readonly ScreenViews _views;
    private readonly List<uint> _shown = [];
    private readonly List<ViewState?> _states = [];
    private SourceList? _listed;

    public ScreenViewsTests()
    {
        var profiles = _folder.Profiles();
        profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true });
        profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        _views = new(_port, profiles, _clock);
        _views.Listed += (_, list) => _listed = list;
    }

    public void Dispose()
    {
        _views.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task Nothing_is_asked_before_the_other_pc_is_ready()
    {
        _port.Connect(Desk);
        Assert.False(_views.Ask(Desk, SourceKind.Screens));
        Assert.Null(Watch());
        State(ScreenAccess.Locked);
        Assert.Null(Watch());
        await _port.NothingAsync();
    }

    [Fact]
    public void A_pc_without_a_state_needs_an_update_and_a_phone_does_not()
    {
        _port.Connect(Desk);
        _port.Connect(Phone);
        _clock.Advance(4.9);
        Assert.False(_views.NeedsUpdate(Desk));
        _clock.Advance(0.2);
        Assert.True(_views.NeedsUpdate(Desk));
        Assert.False(_views.NeedsUpdate(Phone));
        State(ScreenAccess.Off);
        Assert.False(_views.NeedsUpdate(Desk));
    }

    [Fact]
    public async Task A_list_is_taken_only_as_an_answer_and_asked_for_again_after_five_seconds()
    {
        Ready();
        Sources();
        Assert.Null(_listed);
        Assert.True(_views.Ask(Desk, SourceKind.Screens));
        Assert.Equal([0], (await _port.NextAsync(PcMessageType.SourcesAsk)).Content);
        Assert.False(_views.Ask(Desk, SourceKind.Windows));
        _clock.Advance(5);
        Assert.True(_views.Ask(Desk, SourceKind.Screens));
        Sources();
        Assert.Equal("Screen 1", Assert.Single(_listed!.Items).Name);
        Assert.True(_views.Ask(Desk, SourceKind.Windows));
    }

    [Fact]
    public async Task A_view_shows_its_pictures_and_reports_them()
    {
        var view = await StartAsync();
        Assert.Equal(1, _port.Holds);
        Assert.True(view.IsWaiting);
        view.AskAlone();
        await _port.NothingAsync();
        _port.Open(Desk, true);
        Assert.False(view.IsWaiting);

        Frame(1, 1);
        Frame(1, 2);
        view.Handled(3);
        view.Handled(2);
        Assert.Equal([1u, 2u], _shown);
        Assert.Equal((1u, 2u), (await _port.NextAsync(PcMessageType.FrameShown)).AsFrameShown);
        view.AskAlone();
        Assert.Equal(1u, (await _port.NextAsync(PcMessageType.FrameAsk)).AsView);
        Assert.Throws<InvalidDataException>(() => Frame(1, 2));
        Assert.Throws<InvalidDataException>(() => Frame(2, 1));
    }

    [Fact]
    public async Task A_picture_can_arrive_before_the_answer()
    {
        Ready();
        Watch();
        await _port.NextAsync(PcMessageType.Watch);
        Frame(1, 1);
        Assert.Equal([1u], _shown);
    }

    [Fact]
    public async Task Nothing_is_reported_over_a_new_connection_before_its_first_picture()
    {
        var view = await StartAsync();
        _port.Open(Desk, true);
        Frame(1, 1);
        _port.Open(Desk, false);
        _port.Open(Desk, true);
        view.Handled(1);
        view.AskAlone();
        await _port.NothingAsync();
    }

    [Fact]
    public async Task The_end_by_the_user_is_sent_once_and_later_messages_are_ignored()
    {
        var view = await StartAsync();
        view.End();
        view.End();
        Assert.Equal(1u, (await _port.NextAsync(PcMessageType.WatchEnd)).AsView);
        Frame(1, 1);
        View(new(1, ViewStatus.Live, 100, 100));
        await _port.NothingAsync();
        Assert.Empty(_shown);
        Assert.Equal(0, _port.Holds);
        Assert.True(view.IsEnded);
    }

    [Fact]
    public async Task The_end_by_the_other_pc_arrives_with_its_reason()
    {
        var view = await StartAsync();
        View(new(1, ViewStatus.Paused, Reason: ViewReason.Locked));
        View(new(1, ViewStatus.Ended, Reason: ViewReason.Stopped));
        Assert.Equal([ViewStatus.Live, ViewStatus.Paused, ViewStatus.Ended], _states.Select(state => state!.Status));
        Assert.Equal(ViewReason.Stopped, view.State!.Reason);
        Assert.Equal(0, _port.Holds);
        await _port.NothingAsync();
    }

    [Fact]
    public async Task An_end_with_a_fault_is_answered_so_that_the_other_pc_frees_the_view()
    {
        var view = await StartAsync();
        View(new(1, ViewStatus.Ended, Reason: ViewReason.Failed));
        Assert.Equal(1u, (await _port.NextAsync(PcMessageType.WatchEnd)).AsView);
        Assert.True(view.IsEnded);
    }

    [Fact]
    public async Task A_size_larger_than_asked_ends_the_view()
    {
        Ready();
        var view = Watch()!;
        await _port.NextAsync(PcMessageType.Watch);
        View(new(1, ViewStatus.Live, 1921, 1080));
        await _port.NextAsync(PcMessageType.WatchEnd);
        Assert.Equal(ViewReason.Failed, view.State!.Reason);
    }

    [Fact]
    public async Task No_answer_for_ten_seconds_ends_the_view()
    {
        Ready();
        var silent = Watch()!;
        await _port.NextAsync(PcMessageType.Watch);
        _clock.Advance(10);
        await _port.NextAsync(PcMessageType.WatchEnd);
        Assert.Equal(ViewReason.Failed, silent.State!.Reason);

        var answered = Watch()!;
        Assert.Equal(2u, (await _port.NextAsync(PcMessageType.Watch)).AsWatch.View);
        View(new(2, ViewStatus.Live, 1920, 1080));
        _clock.Advance(20);
        Assert.False(answered.IsEnded);
    }

    [Fact]
    public async Task A_lost_session_ends_the_view_without_a_reason_and_numbers_start_again()
    {
        var view = await StartAsync();
        _port.Disconnect(Desk);
        Assert.Equal(new ViewState(1, ViewStatus.Ended), view.State);
        Assert.Equal(ScreenAccess.Off, _views.AccessOf(Desk));
        Assert.Equal(0, _port.Holds);
        await _port.NothingAsync();
        await StartAsync();
    }

    [Fact]
    public async Task Three_failed_connections_end_the_views()
    {
        var view = await StartAsync();
        _port.Fail(Desk);
        await _port.NextAsync(PcMessageType.WatchEnd);
        Assert.Equal(ViewReason.Failed, view.State!.Reason);
    }

    private async Task<ScreenView> StartAsync()
    {
        Ready();
        var view = Watch()!;
        Assert.Equal(new WatchRequest(1, 7, 1920, 1080, 60, 20_000), (await _port.NextAsync(PcMessageType.Watch)).AsWatch);
        View(new(1, ViewStatus.Live, 1920, 1080));
        return view;
    }

    private void Ready()
    {
        _port.Connect(Desk);
        State(ScreenAccess.Ready);
        Assert.Equal(ScreenAccess.Ready, _views.AccessOf(Desk));
    }

    private ScreenView? Watch() =>
        _views.Watch(Desk, 7, ScreenQuality.Balanced, false, frame => _shown.Add(frame.Number), view => _states.Add(view.State));

    private void State(ScreenAccess access) => _port.Receive(Desk, PcMessageType.ScreenState, ScreenMessage.Write(access));

    private void Sources() => _port.Receive(Desk, PcMessageType.Sources,
        ScreenMessage.Write(new SourceList(SourceKind.Screens, [new(7, "Screen 1", 2560, 1440)])));

    private void View(ViewState state) => _port.Receive(Desk, PcMessageType.WatchState, ScreenMessage.Write(state));

    private void Frame(uint view, uint number) =>
        _port.Receive(Desk, PcMessageType.Frame, ScreenMessage.Write(new ScreenFrame(view, number, number == 1, [1])));
}
