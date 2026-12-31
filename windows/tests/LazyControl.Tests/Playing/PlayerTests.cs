using LazyControl.Core;
using LazyControl.Tests.Manage;
using State = LazyControl.Core.Playing;

namespace LazyControl.Tests.Playing;

public sealed class PlayerTests : IDisposable
{
    private const string Cover = "3c58373676a22a0280f7a2072f58c830";
    private static readonly State Song = new(PlayerState.Playing, "Music", 1, "Song", "Artist", 10_000, 60_000, Cover: Cover)
    {
        Can = [PlayerAction.Pause, PlayerAction.Seek]
    };
    private readonly ManualClock _clock = new();
    private readonly List<State> _sent = [];
    private readonly PlayerSender _sender;

    public PlayerTests()
    {
        _sender = new(_clock);
        _sender.Begin((type, content) =>
        {
            Assert.Equal(PcMessageType.Playing, type);
            _sent.Add(State.Read(content));
            return Task.FromResult(true);
        });
    }

    public void Dispose() => _sender.Dispose();

    [Fact]
    public void ThePositionCountsOnOnlyWhilePlaying()
    {
        var player = new RemotePlayer(_clock);
        player.Take(Song);
        _clock.Advance(5);
        Assert.Equal(15_000, player.Position);
        _clock.Advance(100);
        Assert.Equal(60_000, player.Position);
        player.Take(Song with { Speed = 200 });
        _clock.Advance(5);
        Assert.Equal(20_000, player.Position);
        player.Take(Song with { State = PlayerState.Paused });
        _clock.Advance(5);
        Assert.Equal(10_000, player.Position);
        player.Take(Song with { Position = null });
        Assert.Null(player.Position);
        player.Take(Song with { Position = 70_000 });
        _clock.Advance(1);
        Assert.Equal(70_000, player.Position);
    }

    [Fact]
    public void AnEndedSessionStopsThePositionAndTakesNoAction()
    {
        var player = new RemotePlayer(_clock);
        player.Take(Song);
        _clock.Advance(5);
        player.End();
        _clock.Advance(5);
        Assert.Equal((15_000, false), (player.Position, player.IsCurrent));
        Assert.Null(player.Act(PlayerAction.Pause, null, null));
    }

    [Fact]
    public void OnlyWhatThePlayerOffersIsSent()
    {
        var player = new RemotePlayer(_clock);
        Assert.Null(player.Act(PlayerAction.Pause, null, null));
        player.Take(Song);
        Assert.Equal(new(PlayerAction.Pause), player.Act(PlayerAction.Pause, null, null));
        Assert.Null(player.Act(PlayerAction.Next, null, null));
        Assert.Equal(new(PlayerAction.Seek, 1, 30_000), player.Act(PlayerAction.Seek, 1, 30_000));
        Assert.Equal(new(PlayerAction.Seek, 1, 60_000), player.Act(PlayerAction.Seek, 1, 90_000));
        Assert.Null(player.Act(PlayerAction.Seek, 2, 30_000));
        Assert.Null(player.Act(PlayerAction.Seek, 1, -1));
        Assert.Null(player.Act(PlayerAction.Seek, 1, null));
    }

    [Fact]
    public void TheSourceAnswersOnlyWhenAsked()
    {
        Allow(Song);
        Assert.Empty(_sent);
        _sender.SetWanted(true);
        Assert.Equal([PlayerState.Playing], Taken());
        _sender.SetWanted(true);
        Assert.Equal([PlayerState.Playing], Taken());
        Allow(null);
        Assert.Equal([PlayerState.None], Taken());
        _sender.Update(isAllowed: false, Now(Song));
        Assert.Equal([PlayerState.Off], Taken());
        _sender.Update(isAllowed: false, Now(Song with { Track = 2 }));
        Assert.Empty(Taken());
        _sender.SetWanted(false);
        Allow(Song);
        Assert.Empty(Taken());
    }

    [Fact]
    public void PassingTimeSendsNothingButAJumpDoes()
    {
        Allow(Song);
        _sender.SetWanted(true);
        Taken();
        _clock.Advance(10);
        Allow(Song with { Position = 20_000 });
        Allow(Song with { Position = 21_900 });
        Allow(Song with { Position = 18_100 });
        Assert.Empty(Taken());
        Allow(Song with { Position = 23_000 });
        Assert.Equal(23_000, _sent.Single().Position);
    }

    [Fact]
    public void AStateThatWasReadEarlierIsSentWithItsPositionOfNow()
    {
        Allow(Song);
        _clock.Advance(3);
        _sender.SetWanted(true);
        Assert.Equal(13_000, _sent.Single().Position);
    }

    [Fact]
    public void AtMostFiveGoOutPerSecondAndTheLastStateArrives()
    {
        Allow(Song);
        _sender.SetWanted(true);
        for (var track = 2; track <= 20; track++) Allow(Song with { Track = track });
        Assert.Equal(5, _sent.Count);
        _clock.Advance(1);
        Assert.Equal(6, _sent.Count);
        Assert.Equal(20, _sent[^1].Track);
    }

    [Fact]
    public void TheSourceChecksEachAction()
    {
        Assert.Null(_sender.Check(new(PlayerAction.Pause)));
        Allow(Song);
        Assert.Equal(new(PlayerAction.Pause), _sender.Check(new(PlayerAction.Pause)));
        Assert.Null(_sender.Check(new(PlayerAction.Next)));
        Assert.Null(_sender.Check(new(null)));
        Assert.Null(_sender.Check(new(PlayerAction.Seek, 2, 5)));
        Assert.Equal(new(PlayerAction.Seek, 1, 60_000), _sender.Check(new(PlayerAction.Seek, 1, 99_000)));
        _sender.Update(isAllowed: false, Now(Song));
        Assert.Null(_sender.Check(new(PlayerAction.Pause)));
        Allow(Song);
        _clock.Advance(1);
        for (var i = 0; i < 10; i++) Assert.NotNull(_sender.Check(new(PlayerAction.Pause)));
        Assert.Null(_sender.Check(new(PlayerAction.Pause)));
    }

    [Fact]
    public void ACoverIsNamedOnlyAfterItWasSentAndWhileAllowed()
    {
        Allow(Song);
        Assert.False(_sender.HasNamed(Cover));
        _sender.SetWanted(true);
        Assert.True(_sender.HasNamed(Cover));
        _sender.Update(isAllowed: false, Now(Song));
        Assert.False(_sender.HasNamed(Cover));
    }

    private void Allow(State? state) => _sender.Update(isAllowed: true, state is null ? null : Now(state));

    private PlayerNow Now(State state) => new(state, _clock.GetTimestamp());

    private List<PlayerState> Taken()
    {
        List<PlayerState> taken = [.. _sent.Select(state => state.State)];
        _sent.Clear();
        return taken;
    }
}
