using LazyControl.Core;

namespace LazyControl.Tests.Content;

public sealed class ContentPageTests
{
    public static TheoryData<string> Entries => ContentSamples.Names("contentEntries");

    [Theory]
    [MemberData(nameof(Entries))]
    public async Task EntriesAreCheckedAgainstTheQuestion(string name)
    {
        var sample = ContentSamples.Find("contentEntries", name);
        var area = sample.GetProperty("area").GetString() == "albums" ? ContentArea.Albums : ContentArea.Photos;
        var requests = new ContentRequests();
        requests.Add(new(PcMessageType.ContentAsk, new ContentAsk(7, area, sample.GetProperty("count").GetInt32()).ToBytes()));

        var error = await Record.ExceptionAsync(async () => requests.Answer(await ContentSamples.ReadAsync("contentEntries", name)));

        if (sample.GetProperty("accepted").GetBoolean()) Assert.Null(error);
        else Assert.IsType<InvalidDataException>(error);
    }

    [Fact]
    public async Task AlbumsArrive()
    {
        var albums = (await ContentSamples.ReadAsync("contentPage albums")).AsContentPage.Albums(new(1, ContentArea.Albums, 50));
        Assert.Equal(new AlbumEntry(11, "Camera", 2, 21), albums[0]);
        Assert.Equal(12u, albums[1].Entry);
        Assert.StartsWith("Chuyến đ", albums[1].Name);
    }

    [Fact]
    public async Task PhotosArrive()
    {
        var page = (await ContentSamples.ReadAsync("contentPage photos")).AsContentPage;
        var photo = page.Photos(new(2, ContentArea.Photos, 100))[0];
        Assert.Equal((21u, "IMG_0001.jpg", false, 1767225600000, 3145728L, 4032, 3024),
            (photo.Entry, photo.Name, photo.IsVideo, photo.Time, photo.Size, photo.Width, photo.Height));
        var bare = (await ContentSamples.ReadAsync("contentPage a photo without what may be missing")).AsContentPage;
        Assert.Equal(new PhotoEntry(23, "?", false, 0), Assert.Single(bare.Photos(new(2, ContentArea.Photos, 100))));
    }

    [Theory]
    [InlineData("contentPage with a kind that is not known, which is left out", 1)]
    [InlineData("contentPage with an entry that comes twice, the first one counts", 1)]
    [InlineData("contentPage without entries, the last one", 0)]
    public async Task SomeEntriesAreLeftOut(string name, int count) =>
        Assert.Equal(count, (await ContentSamples.ReadAsync(name)).AsContentPage.Photos(new(2, ContentArea.Photos, 100)).Count);

    [Fact]
    public async Task OfAnEntryThatComesTwiceTheFirstOneCounts() => Assert.Equal("IMG_0001.jpg",
        (await ContentSamples.ReadAsync("contentPage with an entry that comes twice, the first one counts")).AsContentPage.Photos(new(2, ContentArea.Photos, 100))[0].Name);

    [Fact]
    public async Task ANameIsCleaned()
    {
        var name = (await ContentSamples.ReadAsync("contentPage with a name that needs cleaning")).AsContentPage.Photos(new(2, ContentArea.Photos, 100))[0].Name;
        Assert.DoesNotContain(name, char.IsControl);
        var empty = ContentPage.Read("""{"request":2,"items":[{"entry":1,"name":"\u0007 ","kind":"photo","time":0}]}"""u8);
        Assert.Equal("?", empty.Photos(new(2, ContentArea.Photos, 1))[0].Name);
    }

    [Fact]
    public async Task ALengthCountsOnlyForAVideo()
    {
        Assert.Null((await ContentSamples.ReadAsync("contentPage a photo with a length, which is not read")).AsContentPage.Photos(new(2, ContentArea.Photos, 100))[0].Length);
        var video = ContentPage.Read("""{"request":2,"items":[{"entry":1,"name":"a.mp4","kind":"video","time":0,"length":12000}]}"""u8);
        Assert.Equal(12000, video.Photos(new(2, ContentArea.Photos, 1))[0].Length);
    }

    [Fact]
    public async Task TheTokenOfTheNextPageArrives()
    {
        Assert.Equal("0f1e2d3c4b5a69788796a5b4c3d2e1f0", (await ContentSamples.ReadAsync("contentPage without entries and with a next page")).AsContentPage.Next);
        Assert.Null((await ContentSamples.ReadAsync("contentPage without entries, the last one")).AsContentPage.Next);
    }
}
