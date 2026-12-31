using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Content;

public sealed class ContentMessageTests
{
    private const string Token = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";

    public static TheoryData<string> Messages => ContentSamples.Names("contentMessages");
    public static TheoryData<string> Invalid => ContentSamples.Names("contentInvalid");

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task EachSampleIsRead(string name)
    {
        var sample = ContentSamples.Find("contentMessages", name);
        var message = await ContentSamples.ReadAsync(name);
        if (message.Type == PcMessageType.Hello) PcHello.Read(message);

        Assert.Equal(sample.GetProperty("type").GetInt32(), (int)message.Type);
        Assert.Equal(sample.GetProperty("content").GetString(), Convert.ToHexStringLower(message.Content));
        Assert.Equal(sample.GetProperty("message").GetString(), Convert.ToHexStringLower(PcMessage.Pack(message.Type, message.Content)));
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public Task EachInvalidSampleIsRefused(string name) => Assert.ThrowsAsync<InvalidDataException>(async () =>
    {
        var message = await ContentSamples.ReadAsync("contentInvalid", name);
        if (message.Type == PcMessageType.Hello) PcHello.Read(message);
    });

    [Theory]
    [InlineData("hello for content", DeviceKind.Pc)]
    [InlineData("hello for content from a phone", DeviceKind.Phone)]
    public async Task TheHelloNamesTheLook(string name, DeviceKind kind)
    {
        var hello = PcHello.Read(await ContentSamples.ReadAsync(name));
        Assert.Equal((PcPurpose.Content, kind, true), (hello.Purpose, hello.Kind, hello.Look >= 1));
    }

    [Theory]
    [InlineData("\"three\"")]
    [InlineData("0")]
    [InlineData("null")]
    [InlineData("[1]")]
    public void ALookInTheHelloOfAnotherPurposeIsIgnored(string look) => Assert.Equal(PcPurpose.Session, PcHello.Read(new(PcMessageType.Hello,
        Encoding.UTF8.GetBytes("{\"version\":4,\"name\":\"Desk\",\"purpose\":\"session\",\"session\":\"" + Token + "\",\"look\":" + look + "}"))).Purpose);

    [Fact]
    public void AHelloForAnotherPurposeIsWrittenWithoutALook() =>
        Assert.DoesNotContain("look", Encoding.UTF8.GetString(PcJson.Write(new PcHello(4, "Desk", PcPurpose.Session, Token))));

    [Theory]
    [InlineData("contentState ready", AreaState.Ready, false, true)]
    [InlineData("contentState off", AreaState.Off, false, false)]
    [InlineData("contentState none", AreaState.None, false, false)]
    [InlineData("contentState missing", AreaState.Missing, false, false)]
    [InlineData("contentState locked", AreaState.Locked, false, false)]
    [InlineData("contentState with chosen photos only, saved with their place", AreaState.Some, true, true)]
    [InlineData("contentState ready without get", AreaState.Ready, false, false)]
    [InlineData("contentState with an unknown state, counts as off", AreaState.Off, false, false)]
    [InlineData("contentState without fields, counts as off", AreaState.Off, false, false)]
    [InlineData("contentState with areas and actions that came later", AreaState.Ready, false, true)]
    [InlineData("contentState with 16 actions of 32 characters", AreaState.Ready, false, false)]
    public async Task TheStateArrives(string name, AreaState photos, bool keepsPlace, bool mayGet) =>
        Assert.Equal(new ContentState(photos, keepsPlace, mayGet), (await ContentSamples.ReadAsync(name)).AsContentState);

    [Theory]
    [InlineData(AreaState.Off, false, false)]
    [InlineData(AreaState.None, false, false)]
    [InlineData(AreaState.Missing, false, false)]
    [InlineData(AreaState.Locked, true, false)]
    [InlineData(AreaState.Some, true, true)]
    [InlineData(AreaState.Ready, true, true)]
    public void AnAreaIsOpenOrUsable(AreaState photos, bool isOpen, bool isUsable)
    {
        var state = new ContentState(photos);
        Assert.Equal((isOpen, isUsable), (state.IsOpen, state.IsUsable));
    }

    [Theory]
    [InlineData("contentOn, the first look", 1)]
    [InlineData("contentOn with the highest number", 2147483647)]
    [InlineData("contentOn 0, no look", 0)]
    public async Task TheNumberOfTheLookArrives(string name, int look)
    {
        Assert.Equal(look, (await ContentSamples.ReadAsync(name)).AsContentOn);
        Assert.Equal(ContentSamples.Content(name), PcMessage.Number(look));
    }

    [Fact]
    public async Task QuestionsForListsArriveAndAreWritten()
    {
        Assert.Equal(new ContentAsk(1, ContentArea.Albums, 50), (await ContentSamples.ReadAsync("contentAsk albums")).AsContentAsk);
        Assert.Equal(new ContentAsk(5, null, 0), (await ContentSamples.ReadAsync("contentAsk an area that is not known, answered with reason 1")).AsContentAsk);
        Assert.Equal(new ContentAsk(7, ContentArea.Albums, 1), (await ContentSamples.ReadAsync("contentAsk albums with fields of photos, which are not read")).AsContentAsk);
        Assert.Equal(ContentSamples.Content("contentAsk albums"), new ContentAsk(1, ContentArea.Albums, 50).ToBytes());
        Assert.Equal(ContentSamples.Content("contentAsk photos"), new ContentAsk(2, ContentArea.Photos, 100).ToBytes());
        Assert.Equal(ContentSamples.Content("contentAsk the next page of an album"), new ContentAsk(3, ContentArea.Photos, 100, Token, 12).ToBytes());
        Assert.Equal(ContentSamples.Content("contentAsk photos before a time"), new ContentAsk(4, ContentArea.Photos, 200, Before: 1767225600000).ToBytes());
    }

    [Theory]
    [InlineData("contentFailed with reason 1", ContentReason.NotAllowed)]
    [InlineData("contentFailed with reason 2", ContentReason.Gone)]
    [InlineData("contentFailed with reason 3", ContentReason.Unreadable)]
    [InlineData("contentFailed with reason 4", ContentReason.Locked)]
    [InlineData("contentFailed with reason 5", ContentReason.TooMany)]
    [InlineData("contentFailed with reason 6", ContentReason.Cancelled)]
    [InlineData("contentFailed with reason 7", ContentReason.WrongKind)]
    [InlineData("contentFailed with reason 8", ContentReason.LostPlace)]
    [InlineData("contentFailed with reason 0, counts as 3", ContentReason.Unreadable)]
    [InlineData("contentFailed with reason 9, counts as 3", ContentReason.Unreadable)]
    public async Task AFailureArrives(string name, ContentReason reason) =>
        Assert.Equal(new ContentFailure(9, reason), (await ContentSamples.ReadAsync(name)).AsContentFailed);

    [Fact]
    public async Task QuestionsForPicturesArriveAndAreWritten()
    {
        Assert.Equal(9, (await ContentSamples.ReadAsync("contentCancel")).AsContentCancel);
        Assert.Equal(new PictureAsk(10, 21, PictureSize.Small), (await ContentSamples.ReadAsync("pictureAsk small")).AsPictureAsk);
        Assert.Equal(new PictureAsk(2147483647, 4294967295, PictureSize.Small), (await ContentSamples.ReadAsync("pictureAsk with the highest numbers")).AsPictureAsk);
        Assert.Equal(ContentSamples.Content("pictureAsk small"), new PictureAsk(10, 21, PictureSize.Small).ToBytes());
        Assert.Equal(ContentSamples.Content("pictureAsk large"), new PictureAsk(11, 21, PictureSize.Large).ToBytes());
    }

    [Fact]
    public async Task APictureArrives()
    {
        var given = (await ContentSamples.ReadAsync("pictureGiven")).AsPictureGiven;
        Assert.Equal((10, 645, 0xff, 0xd8), (given.Request, given.Jpeg.Length, given.Jpeg[0], given.Jpeg[1]));
    }

    [Fact]
    public async Task ActionsArriveAndAreWritten()
    {
        var get = (await ContentSamples.ReadAsync("contentAct get")).AsContentAct;
        Assert.Equal((12, ContentAction.Get), (get.Request, get.Action));
        Assert.Equal([21u, 22u], get.Entries);
        Assert.Equal([21u], (await ContentSamples.ReadAsync("contentAct get with an entry that comes twice")).AsContentAct.Entries);
        var unknown = (await ContentSamples.ReadAsync("contentAct an action that is not known, answered with unavailable")).AsContentAct;
        Assert.Equal((13, null, 0), (unknown.Request, unknown.Action, unknown.Entries.Count));
        Assert.Equal(ContentSamples.Content("contentAct get"), new ContentAct(12, ContentAction.Get, [21, 22]).ToBytes());
    }

    [Theory]
    [InlineData("contentDone accepted", ContentResult.Accepted, null, true, 0, 0)]
    [InlineData("contentDone refused, notAllowed", ContentResult.Refused, ContentProblem.NotAllowed, false, 0, 0)]
    [InlineData("contentDone refused, locked", ContentResult.Refused, ContentProblem.Locked, false, 0, 0)]
    [InlineData("contentDone refused, gone", ContentResult.Refused, ContentProblem.Gone, false, 0, 0)]
    [InlineData("contentDone refused, wrongKind", ContentResult.Refused, ContentProblem.WrongKind, false, 0, 0)]
    [InlineData("contentDone refused, tooMany", ContentResult.Refused, ContentProblem.TooMany, false, 0, 0)]
    [InlineData("contentDone refused, unavailable", ContentResult.Refused, ContentProblem.Unavailable, false, 0, 0)]
    [InlineData("contentDone refused, error", ContentResult.Refused, ContentProblem.Error, false, 0, 0)]
    [InlineData("contentDone refused, place", ContentResult.Refused, ContentProblem.Place, false, 2, 0)]
    [InlineData("contentDone failed", ContentResult.Failed, ContentProblem.Error, false, 0, 0)]
    [InlineData("contentDone refused with an unknown reason, counts as error", ContentResult.Refused, ContentProblem.Error, false, 0, 0)]
    [InlineData("contentDone refused without a reason, counts as error", ContentResult.Refused, ContentProblem.Error, false, 0, 0)]
    [InlineData("contentDone with an unknown result, counts as failed", ContentResult.Failed, ContentProblem.Error, false, 0, 0)]
    [InlineData("contentDone accepted without an offer, counts as failed for get", ContentResult.Failed, ContentProblem.Error, false, 0, 0)]
    [InlineData("contentDone refused with an offer, which is not read", ContentResult.Refused, ContentProblem.Gone, false, 0, 0)]
    [InlineData("contentDone accepted with a reason, which is not read", ContentResult.Accepted, null, true, 0, 0)]
    public async Task TheResultOfAnActionArrives(string name, ContentResult result, ContentProblem? problem, bool hasOffer, int left, int missing) =>
        Assert.Equal(new ContentDone(12, result, problem, hasOffer ? Token : null, left, missing), (await ContentSamples.ReadAsync(name)).AsContentDone);

    [Theory]
    [InlineData("contentChanged photos", true)]
    [InlineData("contentChanged with 2, which is ignored", false)]
    [InlineData("contentChanged with 0, which is ignored", false)]
    public async Task OnlyAChangeOfThePhotosCounts(string name, bool isPhotos) =>
        Assert.Equal(isPhotos, (await ContentSamples.ReadAsync(name)).AreChangedPhotos);

    [Theory]
    [InlineData(PcMessageType.ContentState, """{"photos":"\ud800"}""")]
    [InlineData(PcMessageType.ContentState, """{"\ud800":1}""")]
    [InlineData(PcMessageType.ContentPage, """{"request":1,"items":[{"entry":1,"\udc00":1}]}""")]
    [InlineData(PcMessageType.ContentAsk, """{"request":1,"area":"\ud800","count":1}""")]
    public Task HalfOfASurrogatePairIsRefused(PcMessageType type, string json) => Assert.ThrowsAsync<InvalidDataException>(() =>
        PcMessage.ReadAsync(new MemoryStream(PcMessage.Pack(type, Encoding.UTF8.GetBytes(json))), CancellationToken.None));

    [Fact]
    public void AMessageAboveType70HasNoMeaning() => Assert.False(Enum.IsDefined((PcMessageType)71));

    [Fact]
    public async Task NothingOfThePhoneIsInTheTextOfTheValues()
    {
        var page = (await ContentSamples.ReadAsync("contentPage photos")).AsContentPage;
        var values = new object[]
        {
            page, page.Photos(new(2, ContentArea.Photos, 100))[0], new AlbumEntry(11, "Camera", 2, 21), new PictureAsk(10, 21, PictureSize.Small),
            new ContentAct(12, ContentAction.Get, [21]), (await ContentSamples.ReadAsync("pictureGiven")).AsPictureGiven,
            new ContentAsk(3, ContentArea.Photos, 100, Token, 21), new ContentDone(12, ContentResult.Accepted, null, Token)
        };
        Assert.All(values, value => Assert.DoesNotMatch("IMG|Camera|21|0f1e", $"{value}"));
    }
}
