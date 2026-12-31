using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Screens;

public sealed class ScreenSharingTests : IDisposable
{
    private const string Laptop = "pc:laptop";
    private const string Phone = "pc:phone";
    private readonly TestFolder _folder = new();
    private readonly ScreenPort _port = new();
    private readonly FakeCapture _capture = new();
    private readonly ManualClock _clock = new();
    private readonly DeviceProfileStore _profiles;
    private readonly ScreenSharing _sharing;

    public ScreenSharingTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Laptop, "Laptop") { Approved = true, SeesThisPc = true });
        _sharing = new(_port, _profiles, _capture, _clock) { IsOn = true };
    }

    public void Dispose()
    {
        _sharing.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task The_state_goes_out_at_the_start_and_at_each_change()
    {
        _port.Connect(Laptop);
        await AssertAccess(ScreenAccess.Ready);
        _sharing.IsLocked = true;
        await AssertAccess(ScreenAccess.Locked);
        _sharing.IsOn = false;
        await AssertAccess(ScreenAccess.Off);
        _sharing.IsLocked = false;
        _sharing.IsOn = true;
        await AssertAccess(ScreenAccess.Ready);
        _profiles.Update(Laptop, profile => profile!.WithSeesThisPc(false));
        await AssertAccess(ScreenAccess.Off);
        _profiles.Update(Laptop, profile => profile!.WithControlsThisPc(true));
        await _port.NothingAsync();
    }

    [Fact]
    public async Task A_phone_and_an_older_pc_get_nothing()
    {
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone, SeesThisPc = true });
        _port.Connect(Phone);
        _port.Connect(Laptop, version: 3);
        Watch(1, 1);
        await _port.NothingAsync();
        Assert.False(_profiles.For(Phone)!.SeesThisPc);
    }

    [Fact]
    public async Task A_list_keeps_the_numbers_of_its_entries()
    {
        var first = await ListAsync();
        Assert.Equal(["Screen 1", "Screen 2"], first.Items.Select(item => item.Name));
        _capture.Items.Reverse();
        var second = await AskAsync();
        Assert.Equal([first.Items[1].Id, first.Items[0].Id], second.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task Without_permission_the_list_is_empty_and_a_view_is_refused()
    {
        var source = (await ListAsync()).Items[0].Id;
        _profiles.Update(Laptop, profile => profile!.WithSeesThisPc(false));
        await AssertAccess(ScreenAccess.Off);
        var lists = _capture.Lists;

        Assert.Empty((await AskAsync()).Items);
        Watch(1, source);
        await AssertEnded(1, ViewReason.Refused);
        Assert.Equal(lists, _capture.Lists);
        Assert.Empty(_capture.Started);
    }

    [Fact]
    public async Task A_view_goes_live_and_sends_pictures_while_the_connection_is_open()
    {
        var view = await StartAsync();
        Assert.Equal(1, _port.Holds);
        Assert.Null(view.Next(true));
        _port.Open(Laptop, true);

        var picture = view.Next(false)!.Value;
        Assert.Equal((1u, true), (picture.Number, picture.IsAlone));
        Assert.True(view.Send(picture, [1, 2, 3]));
        var frame = (await _port.NextAsync(PcMessageType.Frame)).AsFrame;
        Assert.Equal((1u, 1u, true), (frame.View, frame.Number, frame.IsAlone));
        Assert.Equal([1, 2, 3], frame.Picture);
    }

    [Fact]
    public async Task A_new_connection_begins_with_a_picture_that_stands_alone()
    {
        var view = await StartAsync();
        _port.Open(Laptop, true);
        for (var index = 0; index < 3; index++)
        {
            Assert.True(view.Send(view.Next(true)!.Value, [1]));
            await _port.NextAsync(PcMessageType.Frame);
            _clock.Advance(0.1);
        }
        Assert.Null(view.Next(true));

        _port.Open(Laptop, false);
        Assert.Null(view.Next(true));
        _port.Open(Laptop, true);
        Assert.Equal((4u, true), (view.Next(false)!.Value.Number, true));
    }

    [Fact]
    public async Task Locking_pauses_each_view_and_no_picture_goes_out()
    {
        var view = await StartAsync();
        _port.Open(Laptop, true);
        var compressing = view.Next(true)!.Value;
        _sharing.IsLocked = true;
        Assert.Equal(new ViewState(1, ViewStatus.Paused, Reason: ViewReason.Locked), (await _port.NextAsync(PcMessageType.WatchState)).AsWatchState);
        await AssertAccess(ScreenAccess.Locked);
        Assert.False(view.Send(compressing, [1]));
        Assert.Null(view.Next(true));
        Assert.False(view.Ended.IsCancellationRequested);

        _sharing.IsLocked = false;
        Assert.Equal(new ViewState(1, ViewStatus.Live, 1920, 1080), (await _port.NextAsync(PcMessageType.WatchState)).AsWatchState);
        await AssertAccess(ScreenAccess.Ready);
        Assert.False(view.Send(compressing, [1]));
        Assert.True(view.Next(false)!.Value.IsAlone);
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("stop")]
    [InlineData("connection")]
    public async Task Pictures_that_wait_are_not_sent_after_the_view_stops_sending(string reason)
    {
        var view = await StartAsync();
        _port.Open(Laptop, true);
        var slow = new TaskCompletionSource();
        _port.Slowness = slow.Task;
        for (var index = 0; index < 3; index++)
        {
            Assert.True(view.Send(view.Next(true)!.Value, [1]));
            _clock.Advance(0.1);
        }
        Assert.Equal(1u, (await _port.NextAsync(PcMessageType.Frame)).AsFrame.Number);

        if (reason == "lock") _sharing.IsLocked = true;
        else if (reason == "stop") _sharing.Stop(Laptop);
        else _port.Open(Laptop, true);
        if (reason != "connection")
        {
            await _port.NextAsync(PcMessageType.WatchState);
            await _port.NextAsync(PcMessageType.ScreenState);
        }
        slow.SetResult();
        await _port.NothingAsync();

        if (reason != "lock") return;
        _sharing.IsLocked = false;
        await _port.NextAsync(PcMessageType.WatchState);
        await AssertAccess(ScreenAccess.Ready);
        Assert.Equal((4u, true), (view.Next(false)!.Value.Number, true));
    }

    [Fact]
    public async Task Turning_the_switch_off_refuses_a_running_view()
    {
        var view = await StartAsync();
        _sharing.IsOn = false;
        await AssertEnded(1, ViewReason.Refused);
        Assert.True(view.Ended.IsCancellationRequested);
    }

    [Fact]
    public async Task A_new_size_and_a_request_begin_with_a_picture_that_stands_alone()
    {
        var view = await StartAsync();
        _port.Open(Laptop, true);
        view.Send(view.Next(true)!.Value, [1]);
        await _port.NextAsync(PcMessageType.Frame);
        view.Show(1280, 720, false);
        Assert.Equal(1280, (await _port.NextAsync(PcMessageType.WatchState)).AsWatchState.Width);
        _clock.Advance(1);
        Assert.True(view.Next(false)!.Value.IsAlone);
        _clock.Advance(1);
        Assert.Null(view.Next(false));
        _port.Receive(Laptop, PcMessageType.FrameAsk, [1, 0, 0, 0]);
        Assert.True(view.Next(false)!.Value.IsAlone);
    }

    [Fact]
    public void Revoking_the_pairing_removes_the_permission_and_the_stop()
    {
        var revoked = _profiles.For(Laptop)!.WithSeeingStopped().Revoked();
        Assert.Equal((false, false), (revoked.SeesThisPc, revoked.SeeingStopped));
    }

    [Fact]
    public async Task Stop_ends_the_views_and_lasts_until_the_user_allows_it_again()
    {
        var view = await StartAsync();
        _sharing.Stop(Laptop);
        await AssertEnded(1, ViewReason.Stopped);
        await AssertAccess(ScreenAccess.Off);
        Assert.True(view.Ended.IsCancellationRequested);
        Assert.Empty(_sharing.Views);
        Assert.Equal(0, _port.Holds);
        Watch(2, 5);
        await AssertEnded(2, ViewReason.Stopped);

        Assert.False(_folder.Profiles().For(Laptop)!.MaySeeThisPc);
        _profiles.Update(Laptop, profile => profile!.WithSeesThisPc(true));
        await AssertAccess(ScreenAccess.Ready);
    }

    [Fact]
    public async Task At_most_four_views_run_and_paused_ones_count()
    {
        var source = (await ListAsync()).Items[0].Id;
        _capture.OnStart = view => view.Pause(ViewReason.Minimized);
        for (uint number = 1; number <= 4; number++)
        {
            Watch(number, source);
            await _port.NextAsync(PcMessageType.WatchState);
        }
        Watch(5, source);
        await AssertEnded(5, ViewReason.Busy);

        _port.Receive(Laptop, PcMessageType.WatchEnd, [2, 0, 0, 0]);
        Watch(6, source);
        Assert.Equal(ViewStatus.Paused, (await _port.NextAsync(PcMessageType.WatchState)).AsWatchState.Status);
    }

    [Fact]
    public async Task A_source_that_is_not_known_is_closed()
    {
        var known = (await ListAsync()).Items.Select(item => item.Id).ToList();
        Watch(1, Enumerable.Range(1, 3).Select(id => (uint)id).First(id => !known.Contains(id)));
        await AssertEnded(1, ViewReason.Closed);
    }

    [Fact]
    public async Task A_capture_that_does_not_start_fails()
    {
        var source = (await ListAsync()).Items[0].Id;
        _capture.OnStart = _ => throw new InvalidOperationException();
        Watch(1, source);
        await AssertEnded(1, ViewReason.Failed);
        _capture.OnStart = view => view.End(ViewReason.Closed);
        Watch(2, source);
        await AssertEnded(2, ViewReason.Closed);
    }

    [Fact]
    public async Task Numbers_of_views_only_count_up_and_unknown_ones_are_refused()
    {
        await StartAsync();
        Assert.Throws<InvalidDataException>(() => Watch(1, 5));
        Assert.Throws<InvalidDataException>(() => _port.Receive(Laptop, PcMessageType.WatchEnd, [2, 0, 0, 0]));
        Assert.Throws<InvalidDataException>(() => _port.Receive(Laptop, PcMessageType.Point, [2, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Throws<InvalidDataException>(() => _port.Receive(Laptop, PcMessageType.FrameShown, [1, 0, 0, 0, 1, 0, 0, 0]));

        _port.Receive(Laptop, PcMessageType.WatchEnd, [1, 0, 0, 0]);
        _port.Receive(Laptop, PcMessageType.FrameAsk, [1, 0, 0, 0]);
        _port.Receive(Laptop, PcMessageType.WatchEnd, [1, 0, 0, 0]);
        await _port.NothingAsync();
        Assert.Empty(_sharing.Views);
    }

    [Fact]
    public async Task Restore_needs_the_permission_to_control()
    {
        var source = (await ListAsync()).Items[0].Id;
        Watch(1, source, restore: true);
        _profiles.Update(Laptop, profile => profile!.WithControlsThisPc(true));
        Watch(2, source, restore: true);
        Watch(3, source);
        Assert.Equal([false, true, false], _capture.Started.Select(view => view.Restore));
    }

    [Fact]
    public async Task A_lost_session_ends_the_views_without_a_message()
    {
        var view = await StartAsync();
        _port.Disconnect(Laptop);
        Assert.True(view.Ended.IsCancellationRequested);
        Assert.Equal(0, _port.Holds);
        await _port.NothingAsync();

        _port.Connect(Laptop);
        await AssertAccess(ScreenAccess.Ready);
        Assert.Empty(_sharing.Views);
    }

    [Fact]
    public async Task Three_failed_connections_end_the_views()
    {
        await StartAsync();
        _port.Fail(Laptop);
        await AssertEnded(1, ViewReason.Failed);
        Assert.Equal(0, _port.Holds);
    }

    [Fact]
    public async Task A_picture_larger_than_asked_is_a_fault_of_the_capture()
    {
        var view = await StartAsync();
        Assert.Throws<ArgumentOutOfRangeException>(() => view.Show(1921, 1080, false));
        await _port.NothingAsync();
    }

    private async Task<SharedView> StartAsync()
    {
        var source = (await ListAsync()).Items[1].Id;
        _capture.OnStart = view => view.Show(1920, 1080, false);
        Watch(1, source);
        Assert.Equal(new ViewState(1, ViewStatus.Live, 1920, 1080), (await _port.NextAsync(PcMessageType.WatchState)).AsWatchState);
        var started = Assert.Single(_capture.Started);
        Assert.Equal("two", started.Source);
        Assert.Same(started, Assert.Single(_sharing.Views));
        return started;
    }

    private async Task<SourceList> ListAsync()
    {
        _port.Connect(Laptop);
        await AssertAccess(ScreenAccess.Ready);
        return await AskAsync();
    }

    private async Task<SourceList> AskAsync()
    {
        _port.Receive(Laptop, PcMessageType.SourcesAsk, [0]);
        return (await _port.NextAsync(PcMessageType.Sources)).AsSources;
    }

    private void Watch(uint number, uint source, bool restore = false) => _port.Receive(Laptop, PcMessageType.Watch,
        ScreenMessage.Write(new WatchRequest(number, source, 1920, 1080, 60, 20_000, restore)));

    private async Task AssertAccess(ScreenAccess expected) =>
        Assert.Equal(expected, (await _port.NextAsync(PcMessageType.ScreenState)).AsScreenState);

    private async Task AssertEnded(uint number, ViewReason reason) => Assert.Equal(new ViewState(number, ViewStatus.Ended, Reason: reason),
        (await _port.NextAsync(PcMessageType.WatchState)).AsWatchState);
}
