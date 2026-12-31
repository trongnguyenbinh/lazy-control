using System.IO;
using LazyControl.Core;
using Windows.ApplicationModel;
using Windows.Media.Control;

namespace LazyControl;

public sealed class WindowsPlayers : ISystemPlayers
{
    private readonly object _gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private SystemPlayer? _current;
    private (string App, string? Title, string? Artist, byte[]? Cover)? _cover;
    private Task _reading = Task.CompletedTask;
    private int _isWaiting;
    private bool _isOn;

    public SystemPlayer? Current
    {
        get
        {
            lock (_gate) return _current;
        }
    }

    public event Action? Changed;

    public void SetOn(bool on)
    {
        lock (_gate)
        {
            if (_isOn == on) return;
            _isOn = on;
            if (!on) _current = null;
        }
        Refresh();
    }

    public void Act(string appId, PlayerAction action, TimeSpan? position) => _ = ActAsync(appId, action, position);

    public void Dispose() => SetOn(false);

    private void Refresh()
    {
        if (Interlocked.Exchange(ref _isWaiting, 1) == 1) return;
        lock (_gate) _reading = ReadAfterAsync(_reading);
    }

    private async Task ReadAfterAsync(Task previous)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.SuppressThrowing);
        Interlocked.Exchange(ref _isWaiting, 0);
        try
        {
            bool isOn;
            lock (_gate) isOn = _isOn;
            await FollowAsync(isOn).ConfigureAwait(false);
            Keep(isOn && _session is { } session ? await ReadAsync(session).ConfigureAwait(false) : null);
        }
        catch (Exception)
        {
            Keep(null);
        }
    }

    private void Keep(SystemPlayer? player)
    {
        lock (_gate)
        {
            if (!_isOn) player = null;
            if (player is null && _current is null) return;
            _current = player;
        }
        Changed?.Invoke();
    }

    private async Task FollowAsync(bool isOn)
    {
        if (!isOn)
        {
            if (_manager is not null) _manager.CurrentSessionChanged -= OnSession;
            _manager = null;
            Use(null);
            _cover = null;
            return;
        }
        if (_manager is null)
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnSession;
        }
        Use(_manager.GetCurrentSession());
    }

    private void Use(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_session is { } old)
        {
            old.MediaPropertiesChanged -= OnMedia;
            old.PlaybackInfoChanged -= OnPlayback;
            old.TimelinePropertiesChanged -= OnTimeline;
        }
        _session = session;
        if (session is null) return;
        session.MediaPropertiesChanged += OnMedia;
        session.PlaybackInfoChanged += OnPlayback;
        session.TimelinePropertiesChanged += OnTimeline;
    }

    private void OnSession(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) => Refresh();

    private void OnMedia(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) => Refresh();

    private void OnPlayback(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) => Refresh();

    private void OnTimeline(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args) => Refresh();

    private async Task<SystemPlayer?> ReadAsync(GlobalSystemMediaTransportControlsSession session)
    {
        var media = await session.TryGetMediaPropertiesAsync();
        var playback = session.GetPlaybackInfo();
        if (media is null || playback is null) return null;
        var appId = session.SourceAppUserModelId;
        if (_cover is not { } known || known.App != appId || known.Title != media.Title || known.Artist != media.Artist || known.Cover is null)
            _cover = known = (appId, media.Title, media.Artist, await SmallPng.ReadAsync(media.Thumbnail));
        var isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var speed = playback.PlaybackRate ?? 1;
        var timeline = PlayerTimeline.From(session.GetTimelineProperties(), isPlaying ? speed : 0, DateTimeOffset.UtcNow);
        return new(appId, NameOf(appId), isPlaying, media.Title, media.Artist, timeline.Position, timeline.Length, speed, ActionsOf(playback.Controls),
            TimeProvider.System.GetTimestamp(), known.Cover);
    }

    private async Task ActAsync(string appId, PlayerAction action, TimeSpan? position)
    {
        try
        {
            if (_session is not { } session || session.SourceAppUserModelId != appId) return;
            _ = action switch
            {
                PlayerAction.Play => await session.TryPlayAsync(),
                PlayerAction.Pause => await session.TryPauseAsync(),
                PlayerAction.Next => await session.TrySkipNextAsync(),
                PlayerAction.Previous => await session.TrySkipPreviousAsync(),
                PlayerAction.Seek when position is { } target =>
                    await session.TryChangePlaybackPositionAsync((session.GetTimelineProperties().StartTime + target).Ticks),
                _ => false
            };
        }
        catch (Exception)
        {
            Refresh();
        }
    }

    private static List<PlayerAction> ActionsOf(GlobalSystemMediaTransportControlsSessionPlaybackControls controls)
    {
        List<PlayerAction> actions = [];
        if (controls.IsPlayEnabled) actions.Add(PlayerAction.Play);
        if (controls.IsPauseEnabled) actions.Add(PlayerAction.Pause);
        if (controls.IsNextEnabled) actions.Add(PlayerAction.Next);
        if (controls.IsPreviousEnabled) actions.Add(PlayerAction.Previous);
        if (controls.IsPlaybackPositionEnabled) actions.Add(PlayerAction.Seek);
        return actions;
    }

    private static string NameOf(string appId)
    {
        try
        {
            if (AppInfo.GetFromAppUserModelId(appId)?.DisplayInfo.DisplayName is { Length: > 0 } name) return name;
        }
        catch (Exception)
        {
            return Path.GetFileNameWithoutExtension(appId);
        }
        return Path.GetFileNameWithoutExtension(appId);
    }
}

public sealed record PlayerTimeline(TimeSpan? Position, TimeSpan? Length)
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    public static PlayerTimeline From(GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline, double speed, DateTimeOffset now) =>
        timeline is null ? new(null, null) : Of(timeline.StartTime, timeline.EndTime, timeline.Position, timeline.LastUpdatedTime, speed, now);

    public static PlayerTimeline Of(TimeSpan start, TimeSpan end, TimeSpan position, DateTimeOffset updated, double speed, DateTimeOffset now)
    {
        if (end <= start) return new(null, null);
        var length = end - start;
        var age = now - updated;
        var here = position - start + (age > TimeSpan.Zero && age < MaxAge && speed > 0 ? age * speed : TimeSpan.Zero);
        return new(here < TimeSpan.Zero ? TimeSpan.Zero : here > length ? length : here, length);
    }
}
