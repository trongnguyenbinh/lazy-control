using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Notices;

namespace LazyControl.Tests.Playing;

public sealed class PlayingMessageTests
{
    public static TheoryData<string> Messages => Samples.Names("playingMessages");
    public static TheoryData<string> Invalid => Samples.Names("playingInvalid");

    [Theory]
    [MemberData(nameof(Messages))]
    public Task EachSampleIsReadAndWritten(string name) => Samples.IsReadAndWrittenAsync("playingMessages", name);

    [Theory]
    [MemberData(nameof(Invalid))]
    public Task EachInvalidSampleIsRefused(string name) => Assert.ThrowsAsync<InvalidDataException>(() => Samples.ReadAsync("playingInvalid", name));

    [Fact]
    public async Task TheFieldsArriveAndAreWrittenAgain()
    {
        var playing = (await Samples.ReadAsync("playingMessages", "playing")).AsPlaying;
        Assert.Equal((PlayerState.Playing, "Music", 3, "Example song", "Example artist"), (playing.State, playing.App, playing.Track, playing.Title, playing.Artist));
        Assert.Equal((61500, 215000, 100, "3c58373676a22a0280f7a2072f58c830"), (playing.Position, playing.Length, playing.Speed, playing.Cover));
        Assert.Equal([PlayerAction.Play, PlayerAction.Pause, PlayerAction.Next, PlayerAction.Previous, PlayerAction.Seek], playing.Can);
        Assert.Equal(Samples.Bytes("playingMessages", "playing", "content"), playing.ToBytes());
        Assert.Equal(PlayerState.Paused, (await Samples.ReadAsync("playingMessages", "playing, paused")).AsPlaying.State);
        var radio = (await Samples.ReadAsync("playingMessages", "playing, a live stream without length and cover")).AsPlaying;
        Assert.Equal((null, null, null, 100), (radio.Position, radio.Length, radio.Cover, radio.Speed));
        Assert.Equal("""{"state":"none"}""", Encoding.UTF8.GetString(LazyControl.Core.Playing.Nothing.ToBytes()));
        Assert.Equal("""{"state":"off"}""", Encoding.UTF8.GetString(LazyControl.Core.Playing.Off.ToBytes()));
    }

    [Fact]
    public async Task UnknownStatesAndActionsAreHarmless()
    {
        Assert.Equal(PlayerState.None, (await Samples.ReadAsync("playingMessages", "playing with an unknown state")).AsPlaying.State);
        Assert.Equal([PlayerAction.Pause], (await Samples.ReadAsync("playingMessages", "playing with an unknown action")).AsPlaying.Can);
        Assert.Null((await Samples.ReadAsync("playingMessages", "playingAct with an unknown action")).AsPlayingAct.Action);
        Assert.Equal(PlayerState.None, LazyControl.Core.Playing.Read("""{"state":"none","app":5,"can":"x"}"""u8).State);
    }

    [Theory]
    [InlineData("""{"state":"playing","app":"","track":1,"can":[]}""")]
    [InlineData("""{"state":"playing","app":"A","track":0,"can":[]}""")]
    [InlineData("""{"state":"playing","app":"A","track":1,"can":[null]}""")]
    [InlineData("""{"state":"playing","app":"A","track":1,"can":["123456789012345678901234567890123"]}""")]
    [InlineData("""{"state":"playing","app":"A","track":1,"can":[],"length":0}""")]
    [InlineData("""{"state":"playing","app":"A","track":1,"can":[],"speed":1001}""")]
    public void AWrongFieldIsRefused(string json) => Assert.Throws<InvalidDataException>(() => LazyControl.Core.Playing.Read(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void ActionsAreWrittenAndRead()
    {
        Assert.Equal("""{"action":"next"}""", Encoding.UTF8.GetString(new PlayingAct(PlayerAction.Next).ToBytes()));
        Assert.Equal("""{"action":"seek","track":3,"position":120000}""", Encoding.UTF8.GetString(new PlayingAct(PlayerAction.Seek, 3, 120000).ToBytes()));
        Assert.Equal(new PlayingAct(PlayerAction.Seek, 3, 120000), PlayingAct.Read("""{"action":"seek","track":3,"position":120000}"""u8));
        Assert.Equal(new PlayingAct(PlayerAction.Pause), PlayingAct.Read("""{"action":"pause","position":-5}"""u8));
    }

    [Fact]
    public void TheTextOfAStateNamesNoTitle() =>
        Assert.Equal("Playing", new LazyControl.Core.Playing(PlayerState.Playing, "Music", 1, "Example song").ToString());
}
