using System.Text;
using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Screens;

public sealed class ScreenMessageTests
{
    private static readonly JsonElement Samples =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;

    public static TheoryData<string> Messages => Names("screenMessages");
    public static TheoryData<string> Invalid => Names("screenInvalid");

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task Each_sample_is_read(string name)
    {
        var sample = Find("screenMessages", name);

        Assert.Equal(sample.GetProperty("type").GetInt32(), (int)(await ReadAsync(sample)).Type);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public Task Each_invalid_sample_is_refused(string name) =>
        Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(Find("screenInvalid", name)));

    [Theory]
    [InlineData("screenState off", ScreenAccess.Off)]
    [InlineData("screenState locked", ScreenAccess.Locked)]
    [InlineData("screenState ready", ScreenAccess.Ready)]
    [InlineData("screenState with an unknown state, counts as off", ScreenAccess.Off)]
    public async Task The_state_arrives(string name, ScreenAccess expected) => Assert.Equal(expected, (await ReadAsync(name)).AsScreenState);

    [Fact]
    public async Task The_sources_arrive()
    {
        var screens = (await ReadAsync("sources, two screens")).AsSources;
        Assert.Equal(SourceKind.Screens, screens.Kind);
        Assert.Equal([new(7, "Screen 1", 2560, 1440), new(4294967295, "Screen 2", 1920, 1080)], screens.Items);
        Assert.Equal("Ghi chú", (await ReadAsync("sources, a window")).AsSources.Items[0].Name);
        Assert.Equal(SourceKind.Windows, (await ReadAsync("sourcesAsk windows")).AsSourcesAsk);
        Assert.Equal(64, (await ReadAsync("sources with a name of 65 characters, the receiver keeps 64")).AsSources.Items[0].Name.Length);
    }

    [Fact]
    public async Task A_watch_arrives()
    {
        Assert.Equal(new WatchRequest(1, 7, 1920, 1080, 60, 20000), (await ReadAsync("watch")).AsWatch);
        Assert.False((await ReadAsync("watch without restore")).AsWatch.Restore);
        Assert.True((await ReadAsync("watch with the largest values and restore")).AsWatch.Restore);
    }

    [Theory]
    [InlineData("watchState paused, minimized", ViewStatus.Paused, ViewReason.Minimized)]
    [InlineData("watchState ended, busy", ViewStatus.Ended, ViewReason.Busy)]
    [InlineData("watchState ended with an unknown reason, counts as failed", ViewStatus.Ended, ViewReason.Failed)]
    [InlineData("watchState ended without a reason, counts as failed", ViewStatus.Ended, ViewReason.Failed)]
    [InlineData("watchState with an unknown state, counts as ended and failed", ViewStatus.Ended, ViewReason.Failed)]
    public async Task The_state_of_a_view_arrives(string name, ViewStatus status, ViewReason reason) =>
        Assert.Equal(new ViewState(1, status, Reason: reason), (await ReadAsync(name)).AsWatchState);

    [Fact]
    public async Task Binary_messages_arrive()
    {
        Assert.Equal(new ViewState(1, ViewStatus.Live, 1280, 720, true), (await ReadAsync("watchState live, software")).AsWatchState);
        var alone = (await ReadAsync("frame that stands alone")).AsFrame;
        Assert.Equal((1u, 1u, true, 17), (alone.View, alone.Number, alone.IsAlone, alone.Picture.Length));
        Assert.False((await ReadAsync("frame that needs earlier ones")).AsFrame.IsAlone);
        Assert.Equal((1u, 2u), (await ReadAsync("frameShown")).AsFrameShown);
        Assert.Equal(new ScreenPoint(258, 100, 300), (await ReadAsync("point, 100 from the left and 300 from the top")).AsPoint);
    }

    [Fact]
    public void Written_messages_match_the_samples()
    {
        Assert.Equal("""{"state":"ready"}""", Text(ScreenMessage.Write(ScreenAccess.Ready)));
        Assert.Equal(Content("sources, two screens"), Text(ScreenMessage.Write(
            new SourceList(SourceKind.Screens, [new(7, "Screen 1", 2560, 1440), new(4294967295, "Screen 2", 1920, 1080)]))));
        Assert.Equal(Content("watch"), Text(ScreenMessage.Write(new WatchRequest(1, 7, 1920, 1080, 60, 20000))));
        Assert.Equal(Content("watchState live"), Text(ScreenMessage.Write(new ViewState(1, ViewStatus.Live, 1920, 1080))));
        Assert.Equal(Content("watchState ended, stopped"), Text(ScreenMessage.Write(new ViewState(1, ViewStatus.Ended, Reason: ViewReason.Stopped))));
        Assert.Equal([1, 0, 0, 0, 2, 0, 0, 0, 0, 9], ScreenMessage.Write(new ScreenFrame(1, 2, false, [9])));
        Assert.Equal([1, 0, 0, 0, 2, 0, 0, 0], ScreenMessage.WriteShown(1, 2));
        Assert.Equal([2, 1, 0, 0, 100, 0, 44, 1], ScreenMessage.Write(new ScreenPoint(258, 100, 300)));
    }

    [Fact]
    public void The_longest_list_fits_into_its_message()
    {
        var items = Enumerable.Range(1, 64).Select(id => new ScreenSource(4294967295 - (uint)id, new string('ệ', 64), 65535, 65535)).ToList();

        Assert.InRange(PcMessage.Pack(PcMessageType.Sources, ScreenMessage.Write(new SourceList(SourceKind.Windows, items))).Length, 25_000, 32_768);
    }

    [Fact]
    public void A_field_name_that_is_no_text_is_refused()
    {
        const string bad = "{\"\\ud800\":1}";
        Assert.Throws<InvalidDataException>(() => ScreenMessage.ReadAccess(Encoding.UTF8.GetBytes(bad)));
        Assert.Throws<InvalidDataException>(() => ScreenMessage.ReadSources(Encoding.UTF8.GetBytes(bad)));
        Assert.Throws<InvalidDataException>(() => ScreenMessage.ReadWatch(Encoding.UTF8.GetBytes(bad)));
        Assert.Throws<InvalidDataException>(() => ScreenMessage.ReadView(Encoding.UTF8.GetBytes(bad)));
        Assert.Throws<InvalidDataException>(() =>
            ScreenMessage.ReadSources(Encoding.UTF8.GetBytes("{\"kind\":\"screens\",\"items\":[" + bad + "]}")));
    }

    [Fact]
    public void Names_and_pictures_are_not_in_the_text_of_the_values()
    {
        Assert.DoesNotContain("Letter", new ScreenSource(7, "Letter to Ann", 800, 600).ToString());
        Assert.DoesNotContain("Letter", new SourceList(SourceKind.Windows, [new(7, "Letter to Ann", 800, 600)]).ToString());
        Assert.Equal("1/2, 3 bytes", new ScreenFrame(1, 2, true, [7, 8, 9]).ToString());
    }

    private static string Text(byte[] content) => Encoding.UTF8.GetString(content);

    private static string Content(string name) => Text(Convert.FromHexString(Find("screenMessages", name).GetProperty("content").GetString()!));

    private static Task<PcMessage> ReadAsync(string name) => ReadAsync(Find("screenMessages", name));

    private static Task<PcMessage> ReadAsync(JsonElement sample) =>
        PcMessage.ReadAsync(new MemoryStream(Convert.FromHexString(sample.GetProperty("message").GetString()!)), CancellationToken.None);

    private static JsonElement Find(string list, string name) =>
        Samples.GetProperty(list).EnumerateArray().Single(sample => sample.GetProperty("name").GetString() == name);

    private static TheoryData<string> Names(string list) =>
        [.. Samples.GetProperty(list).EnumerateArray().Select(sample => sample.GetProperty("name").GetString()!)];
}
