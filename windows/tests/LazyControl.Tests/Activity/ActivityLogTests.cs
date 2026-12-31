using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Activity;

public sealed class ActivityLogTests
{
    private static readonly ActivityDevice Desk = new(1, "Desk");
    private static readonly ActivityDevice Tablet = new(2, "Tablet");
    private readonly ManualClock _clock = new();
    private readonly ActivityLog _log;

    public ActivityLogTests() => _log = new(_clock);

    [Fact]
    public void TheNewestEntryIsFirstAndHasItsTime()
    {
        _log.Add(new(ActivityEvent.Paired, Desk));
        _clock.Advance(60);
        _log.Add(new(ActivityEvent.Connected, Desk));
        Assert.Equal([ActivityEvent.Connected, ActivityEvent.Paired], _log.Entries.Select(entry => entry.Event));
        Assert.Equal([60, 0], _log.Entries.Select(entry => (entry.Time - DateTimeOffset.UnixEpoch).TotalSeconds));
        Assert.Equal(2, _log.Entries.Select(entry => entry.Number).Distinct().Count());
    }

    [Fact]
    public void KeepsFiveHundredEntriesAndDropsTheOldest()
    {
        for (var files = 1; files <= 501; files++) _log.Add(new(ActivityEvent.FilesArrived, Desk) { Files = files });
        Assert.Equal(500, _log.Entries.Count);
        Assert.Equal(501, _log.Entries[0].Files);
        Assert.Equal(2, _log.Entries[^1].Files);
    }

    [Theory]
    [InlineData(ActivityEvent.Connected, true)]
    [InlineData(ActivityEvent.Disconnected, true)]
    [InlineData(ActivityEvent.ControlBegan, true)]
    [InlineData(ActivityEvent.ControlEnded, true)]
    [InlineData(ActivityEvent.ControlledBegan, true)]
    [InlineData(ActivityEvent.ControlledEnded, true)]
    [InlineData(ActivityEvent.Paired, false)]
    [InlineData(ActivityEvent.FilesArrived, false)]
    [InlineData(ActivityEvent.PermissionOn, false)]
    [InlineData(ActivityEvent.LockedHere, false)]
    [InlineData(ActivityEvent.LinkMade, false)]
    public void OnlyConnectionsAndControlAreJoined(ActivityEvent what, bool isJoined)
    {
        _log.Add(new(what, Desk));
        _clock.Advance(1);
        _log.Add(new(what, Desk));
        Assert.Equal(isJoined ? 1 : 2, _log.Entries.Count);
        Assert.Equal(isJoined ? 2 : 1, _log.Entries[0].Times);
    }

    [Fact]
    public void AConnectionThatComesAndGoesFillsTwoEntries()
    {
        for (var round = 0; round < 50; round++)
        {
            _log.Add(new(ActivityEvent.Disconnected, Desk));
            _clock.Advance(5);
            _log.Add(new(ActivityEvent.Connected, Desk));
            _clock.Advance(5);
        }
        Assert.Equal([(ActivityEvent.Connected, 50), (ActivityEvent.Disconnected, 50)], _log.Entries.Select(entry => (entry.Event, entry.Times)));
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(5), _log.Entries[0].Since);
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(495), _log.Entries[0].Time);
    }

    [Theory]
    [InlineData(300, 1)]
    [InlineData(301, 2)]
    public void JoinsWithinFiveMinutesOfTheLastTime(double seconds, int entries)
    {
        _log.Add(new(ActivityEvent.Connected, Desk));
        _clock.Advance(seconds);
        _log.Add(new(ActivityEvent.Connected, Desk));
        Assert.Equal(entries, _log.Entries.Count);
    }

    [Fact]
    public void AJoinedEntryMovesUpAndDevicesStayApart()
    {
        _log.Add(new(ActivityEvent.Connected, Desk));
        _log.Add(new(ActivityEvent.Connected, Tablet));
        _clock.Advance(1);
        _log.Add(new(ActivityEvent.Connected, Desk with { Name = "Desk 2" }));
        Assert.Equal([("Desk 2", 2), ("Tablet", 1)], _log.Entries.Select(entry => (entry.Device!.Name, entry.Times)));
    }

    [Fact]
    public void AnEntryWithAnEarlierTimeIsPutInItsPlace()
    {
        _log.Add(new(ActivityEvent.Paired, Desk));
        _clock.Advance(100);
        _log.Add(new(ActivityEvent.Connected, Desk));
        _log.Add(new(ActivityEvent.SleptHere, Desk) { Time = DateTimeOffset.UnixEpoch.AddSeconds(40) });
        Assert.Equal([ActivityEvent.Connected, ActivityEvent.SleptHere, ActivityEvent.Paired], _log.Entries.Select(entry => entry.Event));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void ANewEntryIsFirstAlsoWhenTheClockWasSetBack(int earlier)
    {
        _clock.Jump(7200);
        for (var files = 1; files <= earlier; files++) _log.Add(new(ActivityEvent.FilesArrived, Desk) { Files = files });
        _clock.Jump(-3600);
        _log.Add(new(ActivityEvent.Paired, Desk));
        _log.Add(new(ActivityEvent.Removed, Desk));
        Assert.Equal([ActivityEvent.Removed, ActivityEvent.Paired, ActivityEvent.FilesArrived], _log.Entries.Take(3).Select(entry => entry.Event));
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(3600), _log.Entries[0].Time);
        Assert.Equal(Math.Min(earlier + 2, 500), _log.Entries.Count);
    }

    [Fact]
    public void AnEntryFromBeforeTheClockWasSetBackIsNotJoined()
    {
        _log.Add(new(ActivityEvent.Connected, Desk));
        _clock.Jump(100);
        _log.Add(new(ActivityEvent.Connected, Tablet));
        _clock.Jump(-1);
        _log.Add(new(ActivityEvent.Connected, Tablet));
        Assert.Equal([("Tablet", 1), ("Tablet", 1), ("Desk", 1)], _log.Entries.Select(entry => (entry.Device!.Name, entry.Times)));
        _clock.Jump(1);
        _log.Add(new(ActivityEvent.Connected, Tablet));
        Assert.Equal([2, 1, 1], _log.Entries.Select(entry => entry.Times));
    }

    [Fact]
    public void OnlyTheLastEntryOfItsKindIsJoined()
    {
        _log.Add(new(ActivityEvent.Connected, Desk));
        _clock.Jump(400);
        _log.Add(new(ActivityEvent.Connected, Desk));
        _clock.Jump(-300);
        _log.Add(new(ActivityEvent.Connected, Desk));
        Assert.Equal([1, 1, 1], _log.Entries.Select(entry => entry.Times));
    }

    [Fact]
    public void AnEntryCanBeCorrected()
    {
        var number = _log.Add(new(ActivityEvent.FilesSendingCancelled, Desk) { Files = 3 });
        _log.Correct(number, ActivityEvent.FilesSent);
        _log.Correct(number + 1, ActivityEvent.FilesSent);
        Assert.Equal((ActivityEvent.FilesSent, 3), (_log.Entries.Single().Event, _log.Entries.Single().Files));
    }

    [Fact]
    public void ClearingEmptiesTheListAndEveryChangeIsTold()
    {
        var changes = 0;
        _log.Changed += () => changes++;
        _log.Clear();
        Assert.Equal(0, changes);
        _log.Add(new(ActivityEvent.Connected, Desk));
        _log.Add(new(ActivityEvent.Connected, Desk));
        _log.Clear();
        Assert.Equal(3, changes);
        Assert.Empty(_log.Entries);
        _log.Add(new(ActivityEvent.Connected, Desk));
        Assert.Equal(1, _log.Entries.Single().Times);
    }

    [Theory]
    [InlineData(ActivityEvent.Paired, ActivityKind.Connections)]
    [InlineData(ActivityEvent.Removed, ActivityKind.Connections)]
    [InlineData(ActivityEvent.Disconnected, ActivityKind.Connections)]
    [InlineData(ActivityEvent.ControlBegan, ActivityKind.Control)]
    [InlineData(ActivityEvent.ControlledEnded, ActivityKind.Control)]
    [InlineData(ActivityEvent.FilesNotAccepted, ActivityKind.Files)]
    [InlineData(ActivityEvent.LinkMade, ActivityKind.Files)]
    [InlineData(ActivityEvent.LinkEnded, ActivityKind.Files)]
    [InlineData(ActivityEvent.LockedHere, ActivityKind.Managing)]
    [InlineData(ActivityEvent.ShutDownSent, ActivityKind.Managing)]
    [InlineData(ActivityEvent.PermissionOff, ActivityKind.Permissions)]
    public void EveryEventHasAKind(ActivityEvent what, ActivityKind kind)
    {
        Assert.Equal(kind, new ActivityEntry(what).Kind);
        Assert.All(Enum.GetValues<ActivityEvent>(), any => Assert.True(Enum.IsDefined(new ActivityEntry(any).Kind)));
    }
}
